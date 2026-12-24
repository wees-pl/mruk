using System.Globalization;
using System.Text.Json;

namespace Mruk.Core;

public sealed record UsageWindow(double Percent, DateTimeOffset ResetsAt);

/// <summary>The parts of Claude Code's status line data that MRUK uses. Limits are missing without a subscription, and before the first answer.</summary>
public sealed record UsageReading(string SessionId, string Project, double? Context, UsageWindow? FiveHours, UsageWindow? Week)
{
    public static UsageReading? TryParse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (Text(root, "session_id") is not { Length: > 0 } session) return null;
            var limits = Child(root, "rate_limits");
            return new(session, HookEvent.ProjectName(Text(root, "cwd")), Number(Child(root, "context_window"), "used_percentage"),
                Window(Child(limits, "five_hour")), Window(Child(limits, "seven_day")));
        }
        catch (JsonException) { return null; }
    }

    private static JsonElement Child(JsonElement of, string name) =>
        of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var v) ? v : default;
    private static string? Text(JsonElement of, string name) => Child(of, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    private static double? Number(JsonElement of, string name) => Child(of, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
    private static UsageWindow? Window(JsonElement of) =>
        Number(of, "used_percentage") is { } used && Number(of, "resets_at") is { } at and > 0 and < 1e11 ? new(used, DateTimeOffset.FromUnixTimeSeconds((long)at)) : null;
}

/// <summary>Remembers how much is used, and says so once before it runs out. Thread-safe.</summary>
public sealed class UsageTracker(TimeProvider? clock = null)
{
    public const double Soon = 80, Nearly = 95, ContextNearly = 90;
    private static readonly CultureInfo Words = CultureInfo.GetCultureInfo("en-GB");

    private sealed class Limit(string name, string label)
    {
        public readonly string Name = name, Label = label;
        public UsageWindow? Now;
        public int Warned;
    }

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Limit _fiveHours = new("5-hour", "5 hours"), _week = new("weekly", "Week");
    private readonly Dictionary<string, UsageReading> _last = [];
    private readonly HashSet<string> _fullContexts = [];
    private readonly Lock _gate = new();

    /// <returns>A warning worth showing, or nothing.</returns>
    public IReadOnlyList<BubbleLine> Apply(UsageReading reading)
    {
        lock (_gate)
        {
            _last.TryGetValue(reading.SessionId, out var before);
            _last[reading.SessionId] = reading;

            var lines = new List<BubbleLine>();
            // A session that has been idle repeats its old numbers, so only a change counts as news.
            if (reading.FiveHours != before?.FiveHours) Update(_fiveHours, reading.FiveHours, lines);
            if (reading.Week != before?.Week) Update(_week, reading.Week, lines);

            if (reading.Context is >= ContextNearly && _fullContexts.Add(reading.SessionId))
                lines.Add(new(LineKind.Text, $"{reading.Project} has used {Percent(reading.Context.Value)} of its context. Claude will summarise it soon."));
            else if (reading.Context is < ContextNearly / 2) _fullContexts.Remove(reading.SessionId);
            return lines;
        }
    }

    private void Update(Limit limit, UsageWindow? now, List<BubbleLine> lines)
    {
        if (now is null || now.ResetsAt <= _clock.GetUtcNow()) return;
        // The reset time can wobble by a little within one window.
        if (limit.Now is null || (now.ResetsAt - limit.Now.ResetsAt).Duration() > TimeSpan.FromMinutes(10)) limit.Warned = 0;
        limit.Now = now;
        var level = now.Percent >= Nearly ? 2 : now.Percent >= Soon ? 1 : 0;
        if (level <= limit.Warned) return;
        limit.Warned = level;
        lines.Add(new(LineKind.Text, $"You have used {Percent(now.Percent)} of your {limit.Name} limit. It resets {When(now.ResetsAt)}."));
    }

    public double? Context(string sessionId)
    {
        lock (_gate) return _last.GetValueOrDefault(sessionId)?.Context;
    }

    public void Forget(string sessionId)
    {
        lock (_gate) { _last.Remove(sessionId); _fullContexts.Remove(sessionId); }
    }

    /// <summary>A meter for each limit that is known and has not been reset since.</summary>
    public IReadOnlyList<BubbleLine> Meters()
    {
        lock (_gate)
            return [.. new[] { _fiveHours, _week }.Where(l => l.Now?.ResetsAt > _clock.GetUtcNow())
                .Select(l => new BubbleLine(LineKind.Meter, $"{l.Label}: {Percent(l.Now!.Percent)}", l.Now.Percent, $"resets {When(l.Now.ResetsAt)}"))];
    }

    private string When(DateTimeOffset at)
    {
        var (then, today) = (TimeZoneInfo.ConvertTime(at, _clock.LocalTimeZone), TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), _clock.LocalTimeZone));
        return then.Date == today.Date ? then.ToString("'at' HH:mm", Words) : then.ToString("ddd 'at' HH:mm", Words);
    }

    /// <summary>Rounded down, so that 100% means it.</summary>
    public static string Percent(double value) => $"{Math.Floor(value):0}%";
}

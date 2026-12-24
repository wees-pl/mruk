namespace Mruk.Core;

/// <summary>Ordered by priority: the highest value across sessions decides the robot's mood.</summary>
public enum Mood { Idle, Done, Working, Failed, Waiting }

public sealed record SessionView(string Id, string Project, Mood Mood, DateTimeOffset Since, Spot? Spot = null);

/// <summary>Something worth saying out loud.</summary>
/// <param name="Text">All of Claude's last message. <paramref name="Detail"/> is its first line.</param>
public sealed record Alert(Mood Mood, string Project, string? Tool, string? Detail, string SessionId = "", string? Text = null);

/// <summary>Turns hook events into per-session state. Thread-safe.</summary>
public sealed class SessionTracker(TimeProvider? clock = null)
{
    private sealed class Session
    {
        public required string Project;
        public Spot? Spot;
        public Mood Mood;
        public DateTimeOffset Since;
        public DateTimeOffset LastSeen;
        public readonly List<string> Pending = [];
    }

    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(12);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, Session> _sessions = [];
    private readonly Lock _gate = new();

    public Alert? Apply(HookEvent e)
    {
        lock (_gate)
        {
            if (e.Name == "SessionEnd")
            {
                _sessions.Remove(e.SessionId);
                return null;
            }

            var now = _clock.GetUtcNow();
            if (!_sessions.TryGetValue(e.SessionId, out var s))
                _sessions[e.SessionId] = s = new Session { Project = e.Project, Since = now };
            s.Project = e.Project;
            s.LastSeen = now;
            s.Spot = e.Spot ?? s.Spot;

            void Set(Mood mood)
            {
                if (s.Mood != mood) { s.Mood = mood; s.Since = now; }
            }

            switch (e.Name)
            {
                case "UserPromptSubmit":
                    s.Pending.Clear();
                    Set(Mood.Working);
                    return null;

                case "PermissionRequest":
                    s.Pending.Add(e.ToolKey ?? "");
                    Set(Mood.Waiting);
                    return new Alert(Mood.Waiting, s.Project, e.ToolName, null, e.SessionId);

                case "PostToolUse" or "PostToolUseFailure":
                    // Another tool finishing in parallel must not clear an unanswered request.
                    if (e.ToolKey is not null) s.Pending.Remove(e.ToolKey);
                    if (s.Pending.Count == 0) Set(Mood.Working);
                    return null;

                case "Notification" when e.NotificationType is "elicitation_dialog" or "elicitation_url_dialog" or "agent_needs_input":
                    Set(Mood.Waiting);
                    return new Alert(Mood.Waiting, s.Project, null, e.Message, e.SessionId);

                case "Stop":
                    s.Pending.Clear();
                    Set(Mood.Done);
                    return new Alert(Mood.Done, s.Project, null, FirstLine(e.Message), e.SessionId, e.Message);

                case "StopFailure":
                    s.Pending.Clear();
                    Set(Mood.Failed);
                    return new Alert(Mood.Failed, s.Project, null, e.Error, e.SessionId);

                case "Interrupt":
                    s.Pending.Clear();
                    Set(Mood.Idle);
                    return null;

                default:
                    return null;
            }
        }
    }

    /// <summary>A request was answered from the bubble. Claude Code itself only reports when the tool has finished.</summary>
    public void Answered(string sessionId, string toolKey)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var s)) return;
            s.Pending.Remove(toolKey);
            if (s.Pending.Count > 0 || s.Mood != Mood.Waiting) return;
            (s.Mood, s.Since) = (Mood.Working, _clock.GetUtcNow());
        }
    }

    public IReadOnlyList<SessionView> Snapshot()
    {
        lock (_gate)
        {
            var cutoff = _clock.GetUtcNow() - StaleAfter;
            foreach (var id in _sessions.Where(p => p.Value.LastSeen < cutoff).Select(p => p.Key).ToList())
                _sessions.Remove(id);

            return [.. _sessions
                .Select(p => new SessionView(p.Key, p.Value.Project, p.Value.Mood, p.Value.Since, p.Value.Spot))
                .OrderByDescending(v => v.Mood).ThenBy(v => v.Since)];
        }
    }

    public Spot? SpotOf(string sessionId)
    {
        lock (_gate) return _sessions.GetValueOrDefault(sessionId)?.Spot;
    }

    public Mood Overall() => Snapshot() is [var first, ..] ? first.Mood : Mood.Idle;

    /// <summary>Clears finished and failed sessions once the user has seen them.</summary>
    public void Acknowledge()
    {
        lock (_gate)
            foreach (var s in _sessions.Values.Where(s => s.Mood is Mood.Done or Mood.Failed))
                s.Mood = Mood.Idle;
    }

    private static string? FirstLine(string? text)
    {
        var line = text?.Split('\n').Select(l => l.Trim(' ', '#', '*', '\r')).FirstOrDefault(l => l.Length > 0);
        return line is { Length: > 110 } ? line[..107] + "..." : line;
    }
}

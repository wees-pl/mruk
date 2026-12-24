namespace Mruk.Core;

/// <summary>Timers that live as long as the app does.</summary>
public sealed class Reminders(TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly List<(DateTimeOffset At, string Text)> _waiting = [];

    public int Count => _waiting.Count;

    public DateTimeOffset Add(TimeSpan delay, string? text)
    {
        var at = _clock.GetUtcNow() + delay;
        _waiting.Add((at, string.IsNullOrWhiteSpace(text) ? $"Your {delay.TotalMinutes:0} minutes are up." : text.Trim()));
        return at;
    }

    public void Clear() => _waiting.Clear();

    /// <summary>Texts whose time has come. Each is returned once.</summary>
    public IReadOnlyList<string> TakeDue()
    {
        if (_waiting.Count == 0) return [];
        var now = _clock.GetUtcNow();
        var due = _waiting.Where(w => w.At <= now).OrderBy(w => w.At).Select(w => w.Text).ToList();
        _waiting.RemoveAll(w => w.At <= now);
        return due;
    }
}

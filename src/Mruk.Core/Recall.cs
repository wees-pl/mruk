namespace Mruk.Core;

/// <summary>Decides when to call the user a second time. There is no third time.</summary>
public sealed class Recall
{
    public static readonly TimeSpan After = TimeSpan.FromMinutes(1);

    private TimeSpan? _due;

    public void Called(TimeSpan now) => _due = now + After;

    /// <summary>The user has reacted, so calling again would only nag.</summary>
    public void Answered() => _due = null;

    /// <summary>True once, when a minute has passed and somebody is still waiting.</summary>
    public bool IsDue(TimeSpan now, bool waiting)
    {
        if (!waiting) _due = null;
        if (_due is not { } due || now < due) return false;
        _due = null;
        return true;
    }
}

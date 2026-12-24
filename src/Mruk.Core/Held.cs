namespace Mruk.Core;

/// <summary>News that arrived while a permission request was in the bubble. It waits until the bubble is free.</summary>
public sealed class Held
{
    private readonly List<Alert> _alerts = [];

    /// <summary>Only the latest news of a session counts.</summary>
    public void Add(Alert alert)
    {
        _alerts.RemoveAll(a => a.SessionId == alert.SessionId);
        _alerts.Add(alert);
    }

    /// <summary>The oldest news that is still true. A session that has moved on since then is skipped.</summary>
    public Alert? Take(IReadOnlyList<SessionView> sessions)
    {
        while (_alerts is [var alert, ..])
        {
            _alerts.RemoveAt(0);
            var now = sessions.FirstOrDefault(s => s.Id == alert.SessionId);
            // A session that was closed has still finished, but no longer waits for anybody.
            if (now is null ? alert.Mood != Mood.Waiting : now.Mood == alert.Mood) return alert;
        }
        return null;
    }
}

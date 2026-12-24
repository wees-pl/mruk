namespace Mruk.Core;

public sealed record Turn(string Question, string Answer);

/// <summary>
/// Questions about one picture. It keeps the eyes it started with, so a picture first shown to the local model
/// is never sent to Claude by a later change in the menu. Held in memory only.
/// </summary>
public sealed class Conversation(byte[] picture, Eyes eyes, Func<IVision> open, TimeProvider? clock = null)
{
    private const int Remembered = 6;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly List<Turn> _turns = [];
    private DateTimeOffset _used = (clock ?? TimeProvider.System).GetUtcNow();

    public bool Expired => _clock.GetUtcNow() - _used > Lifetime;

    public string Note => eyes == Eyes.Claude ? "The picture will be sent to Claude." : "The picture stays on this computer.";

    public async Task<string> AskAsync(string? question)
    {
        _used = _clock.GetUtcNow();
        using var vision = open();
        var answer = await vision.AskAsync(picture, _turns, question);
        _turns.Add(new Turn(VisionPrompt.Question(question), answer));
        if (_turns.Count > Remembered) _turns.RemoveAt(0);
        _used = _clock.GetUtcNow();
        return answer;
    }
}

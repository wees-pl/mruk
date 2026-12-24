namespace Mruk.Core;

/// <summary>The quick task he is finding something out for. Only the newest one may still answer, and nothing said since then is replaced by it.</summary>
public sealed class Newest
{
    private int _count;

    public Trick? Trick { get; private set; }

    /// <returns>A number to finish with, or nothing when he is already at it.</returns>
    public int? Start(Trick trick)
    {
        if (Trick == trick) return null;
        Trick = trick;
        return ++_count;
    }

    public void Cancel() => Trick = null;

    /// <returns>True when the answer is still wanted.</returns>
    public bool Finish(int number)
    {
        if (Trick is null || number != _count) return false;
        Trick = null;
        return true;
    }
}

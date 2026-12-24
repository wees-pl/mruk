namespace Mruk.Core;

/// <summary>Notices a press of the mouse button anywhere outside his own windows, given the mouse several times a second.</summary>
public sealed class ClickOut
{
    private long? _presses, _ours;
    private bool _menu;

    /// <summary>One of his windows got this press. It may have moved or closed by the next look, so its place is no proof.</summary>
    public void Ours(long presses) => _ours = presses;

    /// <param name="presses">How often the button has gone down so far, so that a quick click is not missed.</param>
    /// <param name="over">The pointer is over one of his windows.</param>
    /// <param name="menu">His menu is open. The click that closes it is not meant for him either.</param>
    /// <returns>True once for each press outside. The first call only remembers the count, so the click that woke him does not count.</returns>
    public bool Update(long presses, bool over, bool menu)
    {
        var (before, wasMenu) = (_presses, _menu);
        (_presses, _menu) = (presses, menu);
        return before is not null && before != presses && !over && !menu && !wasMenu && _ours != presses;
    }
}

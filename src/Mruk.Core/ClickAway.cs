namespace Mruk.Core;

/// <summary>Tells a click outside a window from a drag, given the mouse as it is several times a second.</summary>
public sealed class ClickAway
{
    /// <summary>A hand moves a little during a click.</summary>
    private const double Slop = 5;
    /// <summary>Another app may take a moment to come forward after the click.</summary>
    private const double Grace = 0.5;

    private long? _presses;
    private (double X, double Y, bool Outside)? _press;
    private double? _clickedAt;

    /// <param name="presses">How often the button has gone down so far, so that a quick click is not missed.</param>
    /// <param name="active">The window still has the keyboard. Clicks on helpers such as the emoji picker leave it there.</param>
    /// <param name="now">In seconds.</param>
    /// <returns>True when the window was clicked away.</returns>
    public bool Update(long presses, bool down, double x, double y, Box window, bool active, double now)
    {
        // The click that opened the window does not count.
        _presses ??= presses;
        if (presses != _presses)
        {
            (_presses, _clickedAt) = (presses, null);
            _press = (x, y, !window.Contains(x, y));
        }
        if (!down && _press is { } press)
        {
            _press = null;
            if (press.Outside && Math.Abs(x - press.X) + Math.Abs(y - press.Y) < Slop) _clickedAt = now;
        }
        return !active && _clickedAt is { } at && now - at <= Grace;
    }
}

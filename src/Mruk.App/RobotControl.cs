using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Mruk.Core;

namespace Mruk.App;

/// <summary>Shows the rendered pictures of the chosen character.</summary>
internal sealed class RobotControl : Control
{
    /// <summary>How far down the picture everyone's feet are.</summary>
    private const double Feet = 0.8;

    private readonly SkinPlayer _player = new();
    private double _seconds;
    private string? _shown;
    private Bitmap? _picture;
    private double[] _speech = [];
    private double _speaksFrom, _stretch;

    public RobotControl() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    /// <summary>He stretches a little with every syllable.</summary>
    /// <param name="movement">From <see cref="Babble.Movement"/>. Empty makes him stop.</param>
    public void Speak(double[] movement) => (_speech, _speaksFrom) = (movement, _seconds);

    /// <param name="open">He has been poked.</param>
    /// <returns>What he began by himself, if anything.</returns>
    public Sound? Update(Skin skin, Mood mood, double seconds, bool open)
    {
        _player.Advance(seconds - _seconds, mood, open);
        _seconds = seconds;
        var at = (int)((seconds - _speaksFrom) * Babble.MovesPerSecond);
        // Halfway each time, so that he bobs and does not shake.
        var stretch = (_stretch + (at >= 0 && at < _speech.Length ? _speech[at] : 0)) / 2;
        if (stretch < 0.01) stretch = 0;
        if (stretch != _stretch) InvalidateVisual();
        _stretch = stretch;
        var next = Skins.Picture(skin, _player.Frame);
        if (next == _shown) return _player.Stirred;
        _shown = next;
        // Decoded one at a time: keeping all of them would take about 250 MB for each character.
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(next);
        var old = _picture;
        _picture = stream is null ? null : new Bitmap(stream);
        InvalidateVisual();
        old?.Dispose();
        return _player.Stirred;
    }

    public override void Render(DrawingContext context)
    {
        if (_picture is null) return;
        // Taller and a little narrower, with his feet where they are.
        var (w, h) = (Bounds.Width * (1 - 0.015 * _stretch), Bounds.Height * (1 + 0.035 * _stretch));
        context.DrawImage(_picture, new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) * Feet, w, h));
    }
}

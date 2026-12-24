using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Mruk.App;

/// <summary>Holds a glass panel and can switch it off like an old television: it folds into a line of light, which shrinks to a point.</summary>
internal sealed class LightsOut : Panel
{
    private const double Seconds = 0.38, Folded = 0.5, Line = 3;

    private readonly Border _glass, _flash, _light;
    private readonly ScaleTransform _fold = new();

    public LightsOut(Border glass)
    {
        _glass = glass;
        _flash = new Border
        {
            Margin = glass.Margin,
            CornerRadius = glass.CornerRadius,
            Background = Glass.Glow,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        _light = new Border
        {
            Height = Line,
            CornerRadius = new CornerRadius(Line / 2),
            Background = Glass.Text,
            BoxShadow = BoxShadows.Parse("0 0 16 3 #F2B36B"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        foreach (var part in new[] { _glass, _flash })
        {
            part.RenderTransform = _fold;
            part.RenderTransformOrigin = RelativePoint.Center;
        }
        Children.AddRange([_glass, _flash, _light]);
    }

    public void Run(Action done)
    {
        IsHitTestVisible = false;
        var clock = Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000 / 60.0) };
        timer.Tick += (_, _) =>
        {
            var t = clock.Elapsed.TotalSeconds / Seconds;
            Show(Math.Min(t, 1));
            if (t < 1) return;
            timer.Stop();
            done();
        };
        timer.Start();
    }

    /// <param name="t">From 0, all glass, to 1, all gone.</param>
    private void Show(double t)
    {
        var fold = Math.Min(t / Folded, 1);
        var shrink = Math.Max((t - Folded) / (1 - Folded), 0);

        _fold.ScaleY = Math.Max(1 - fold * fold * fold, 0.01);
        // Not IsVisible: the window takes its size from the glass, and would shrink with it.
        _glass.Opacity = fold < 1 ? 1 : 0;
        _flash.Opacity = fold < 1 ? fold * fold * 0.85 : 0;

        _light.Opacity = shrink < 0.8 ? fold * fold : (1 - shrink) / 0.2;
        // Fast at first, so that the point stays visible for a moment.
        _light.Width = Math.Max((Bounds.Width - 2 * Glass.Shadow) * Math.Pow(1 - shrink, 3), Line);
    }
}

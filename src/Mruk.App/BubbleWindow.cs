using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Mruk.Core;

namespace Mruk.App;

/// <summary>The speech bubble. A separate window, so it takes no space around the robot while hidden.</summary>
internal sealed class BubbleWindow : Window
{
    private const double Shadow = Glass.Shadow, Gap = 6;
    private static readonly FontFamily Mono = new("Menlo, Consolas, monospace");
    private readonly StackPanel _lines = new() { Spacing = 7 };
    private Box _robot, _area;
    private readonly Border _arrow;
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 5, 0, 0) };
    // A bubble can appear under a pointer that is about to click something else.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(700);
    private readonly Stopwatch _shown = new();
    private Action? _clicked, _more;

    public BubbleWindow()
    {
        Title = "MRUK says";
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.WidthAndHeight;
        MaxWidth = 400 + 2 * Shadow;

        // Small, and at the bottom right like the one that sends.
        _arrow = Glass.Arrow(24, right: true, () => _more?.Invoke());
        _arrow.Margin = new Thickness(14, 0, -6, -2);
        _arrow.VerticalAlignment = VerticalAlignment.Bottom;
        var row = new DockPanel();
        DockPanel.SetDock(_arrow, Dock.Right);
        row.Children.Add(_arrow);
        row.Children.Add(_lines);
        _lines.VerticalAlignment = VerticalAlignment.Center;
        Content = Glass.Panel(row, new Thickness(18, 14), 18);
        SizeChanged += (_, _) => Place();
    }

    /// <param name="clicked">What a click does besides closing the bubble.</param>
    /// <param name="more">What the arrow does. Without it there is no arrow.</param>
    /// <param name="choices">Buttons under the text. They ignore clicks for a moment after appearing.</param>
    public void Say(IReadOnlyList<BubbleLine> lines, Action? clicked = null, Action? more = null, IReadOnlyList<(string Text, bool Strong, Action Pressed)>? choices = null)
    {
        (_clicked, _more) = (clicked, more);
        _arrow.IsVisible = more is not null;
        _lines.Children.Clear();
        foreach (var line in lines) _lines.Children.Add(line.Pressed is null ? Draw(line) : Link(Draw(line), line.Pressed));
        _buttons.Children.Clear();
        foreach (var (text, strong, pressed) in choices ?? [])
            _buttons.Children.Add(Glass.Button(text, strong, () => _shown.Elapsed > Settle, pressed));
        if (choices is { Count: > 0 }) _lines.Children.Add(_buttons);
        _shown.Restart();
        if (!IsVisible) Show();
        Place();
    }

    /// <summary>A line that goes somewhere. It lights up under the pointer.</summary>
    private Border Link(Control line, Action pressed)
    {
        var link = new Border
        {
            Child = line, Background = Brushes.Transparent, CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3), Margin = new Thickness(-8, -3),
        };
        Glass.Hand(link);
        link.PointerEntered += (_, _) => link.Background = Glass.Hover;
        link.PointerExited += (_, _) => link.Background = Brushes.Transparent;
        link.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Hide();
            pressed();
        };
        return link;
    }

    private static Control Meter(BubbleLine line)
    {
        var aside = new TextBlock { Text = line.Aside, FontSize = 12, LineHeight = 20, Foreground = Glass.Soft, Margin = new Thickness(24, 0, 0, 0) };
        DockPanel.SetDock(aside, Dock.Right);
        var row = new DockPanel();
        row.Children.Add(aside);
        row.Children.Add(new TextBlock { Text = line.Text, FontSize = 14, LineHeight = 20, Foreground = Glass.Body });

        var full = Math.Clamp(line.Value, 0, 100);
        var bar = new Grid { ColumnDefinitions = [new(full, GridUnitType.Star), new(100 - full, GridUnitType.Star)] };
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Glass.Inset };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Glass.Accent });
        return new StackPanel { Spacing = 3, MinWidth = 230, Children = { row, bar } };
    }

    private Control Draw(BubbleLine line)
    {
        if (line.Kind == LineKind.Meter) return Meter(line);
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = line.Kind switch { LineKind.Headline => 16, LineKind.Hint => 12, LineKind.Code => 13, _ => 14 },
            LineHeight = line.Kind switch { LineKind.Headline => 22, LineKind.Hint => 16, LineKind.Code => 18, _ => 20 },
            FontWeight = line.Kind == LineKind.Headline ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = line.Kind switch { LineKind.Headline => Glass.Text, LineKind.Hint => Glass.Soft, _ => Glass.Body },
        };
        if (line.Kind == LineKind.Code)
        {
            text.Text = line.Text;
            text.FontFamily = Mono;
            var box = new Border
            {
                Child = text, Background = Glass.Inset, CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 6),
            };
            Glass.Hand(box);
            box.PointerPressed += async (_, e) =>
            {
                e.Handled = true;
                if (Clipboard is not { } clipboard) return;
                try
                {
                    await clipboard.SetTextAsync(line.Text);
                    text.Text = "Copied";
                    await Task.Delay(900);
                }
                catch (Exception) { text.Text = "Could not copy"; await Task.Delay(1500); }
                text.Text = line.Text;
            };
            return box;
        }

        foreach (var (part, code) in line.Parts())
        {
            var run = new Run(part);
            if (code) (run.FontFamily, run.Foreground) = (Mono, Glass.Accent);
            text.Inlines!.Add(run);
        }
        if (line.Kind != LineKind.Point) return text;

        var row = new DockPanel();
        var dot = new TextBlock { Text = "\u2022", FontSize = 14, LineHeight = 20, Foreground = Glass.Accent, Margin = new Thickness(2, 0, 9, 0) };
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
        row.Children.Add(text);
        return row;
    }

    public void MoveTo(Box robot, Box area)
    {
        if (robot == _robot && area == _area) return;
        _robot = robot;
        _area = area;
        if (IsVisible) Place();
    }

    /// <summary>Above the robot, or below it when there is no room. The shadow may leave the screen.</summary>
    private void Place()
    {
        var (w, h) = ((Bounds.Width - 2 * Shadow) * DesktopScaling, (Bounds.Height - 2 * Shadow) * DesktopScaling);
        var above = _robot.Y - Gap - h;
        var y = above >= _area.Y ? above : _robot.Bottom + Gap;
        var box = Snapping.Clamp(new Box(_robot.CenterX - w / 2, y, w, h), _area);
        Position = new PixelPoint((int)Math.Round(box.X - Shadow * DesktopScaling), (int)Math.Round(box.Y - Shadow * DesktopScaling));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        // The same moment protects a request from being clicked away unseen.
        if (_buttons.Children.Count > 0 && _shown.Elapsed < Settle) return;
        Hide();
        _clicked?.Invoke();
    }
}

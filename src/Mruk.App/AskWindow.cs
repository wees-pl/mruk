using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Mruk.Core;

namespace Mruk.App;

/// <summary>One line of input on dark glass, at the bottom middle of the robot's screen. Enter sends, Escape or a click elsewhere cancels.</summary>
internal sealed class AskWindow : Window
{
    private const double Shadow = Glass.Shadow, Gap = 4, FromBottom = 56;
    private readonly TaskCompletionSource<string?> _answer = new();
    private readonly TextBox _input;
    private readonly Box _robot, _area;
    private readonly Border _glass;
    private readonly LightsOut _lights;
    private readonly ClickAway _clickAway = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly Action _goingOut;
    private bool _dragged, _leaving;

    private AskWindow(string label, string? note, Box robot, Box area, Action goingOut)
    {
        (_robot, _area, _goingOut) = (robot, area, goingOut);
        Title = "Ask MRUK";
        Width = 600 + 2 * Shadow;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _input = new TextBox
        {
            FontSize = 17,
            Padding = new Thickness(0, 6),
            VerticalContentAlignment = VerticalAlignment.Center,
            CaretBrush = Glass.Accent,
        };
        // The theme draws its own box in every state. The glass is the box here.
        foreach (var state in new[] { "", "PointerOver", "Focused" })
        {
            _input.Resources["TextControlBackground" + state] = Brushes.Transparent;
            _input.Resources["TextControlBorderBrush" + state] = Brushes.Transparent;
            _input.Resources["TextControlForeground" + state] = Glass.Text;
        }
        _input.Resources["TextControlBorderThemeThickness"] = new Thickness(0);
        _input.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Send();
            else if (e.Key == Key.Escape) Leave(null);
        };

        var send = Glass.Arrow(34, right: false, Send);
        send.Margin = new Thickness(12, 0, 0, 0);
        send.VerticalAlignment = VerticalAlignment.Center;

        var row = new DockPanel();
        DockPanel.SetDock(send, Dock.Right);
        row.Children.Add(send);
        row.Children.Add(_input);

        var panel = new StackPanel { Spacing = 5 };
        panel.Children.Add(new TextBlock { Text = label, FontSize = 13, Foreground = Glass.Body, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(row);
        panel.Children.Add(new TextBlock
        {
            Text = (note is null ? "" : note + "  ") + "Enter to send, Esc to cancel", FontSize = 11.5,
            Foreground = Glass.Soft, TextWrapping = TextWrapping.Wrap,
        });

        _glass = Glass.Panel(panel, new Thickness(18, 14, 14, 13), 20);
        _glass.VerticalAlignment = VerticalAlignment.Top;
        _glass.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(_glass).Properties.IsLeftButtonPressed) return;
            _dragged = true;
            BeginMoveDrag(e);
        };
        Content = _lights = new LightsOut(_glass);

        // The window opens at a default height and shrinks to its content later, so it is placed again until then.
        SizeChanged += (_, _) => Place();
        Opened += (_, _) =>
        {
            Place();
            Activate();
            _input.Focus();
            Dispatcher.UIThread.Post(Place, DispatcherPriority.Background);
            _watch.Start();
        };
        _watch.Tick += (_, _) => Watch();
        // Elsewhere the mouse cannot be followed outside the window, and losing the keyboard has to do.
        if (!OperatingSystem.IsMacOS()) Deactivated += (_, _) => Leave(null);
        Closed += (_, _) =>
        {
            _watch.Stop();
            _answer.TrySetResult(null);
        };
    }

    private void Send() => Leave(_input.Text ?? "");

    /// <summary>Answers at once, and closes when the light is out.</summary>
    private void Leave(string? answer)
    {
        if (_leaving) return;
        _leaving = true;
        _watch.Stop();
        _input.IsReadOnly = true;
        _answer.TrySetResult(answer);
        _goingOut();
        _lights.Run(Close);
    }

    // Dragging this window, the robot or anything else is not a click, so the question stays.
    private void Watch()
    {
        if (MacDesktop.Button() is not { } button || MacDesktop.Pointer() is not { } pointer) return;
        var (scale, size) = (DesktopScaling, _glass.Bounds.Size);
        var glass = new Box(Position.X + Shadow * scale, Position.Y + Shadow * scale, size.Width * scale, size.Height * scale);
        if (_clickAway.Update(button.Presses, button.Down, pointer.X, pointer.Y, glass, IsActive, _clock.Elapsed.TotalSeconds)) Leave(null);
    }

    // The shadow may leave the screen.
    private void Place()
    {
        if (_dragged) return;
        var scale = DesktopScaling;
        var (edge, w, h) = (Shadow * scale, (Width - 2 * Shadow) * scale, (_glass.DesiredSize.Height - 2 * Shadow) * scale);
        var box = Snapping.BottomMiddle(w, h, FromBottom * scale, Gap * scale, _robot, _area);
        Position = new PixelPoint((int)Math.Round(box.X - edge), (int)Math.Round(box.Y - edge));
    }

    /// <param name="goingOut">Called when the light starts to go out.</param>
    public static Task<string?> AskAsync(string label, string? note, Box robot, Box area, Action goingOut)
    {
        var window = new AskWindow(label, note, robot, area, goingOut);
        window.Show();
        return window._answer.Task;
    }
}

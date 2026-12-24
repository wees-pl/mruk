using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Mruk.App;

/// <summary>Values are documented in the MRUK design system. The one look shared by the bubble, the question window and the menu: dark tinted glass with a bright edge.</summary>
internal static class Glass
{
    /// <summary>Transparent space that a window needs around its glass for the shadow.</summary>
    public const double Shadow = 26;

    public static readonly IBrush Text = Paint(0xFFFFFFFF), Body = Paint(0xFFE6E1F0), Soft = Paint(0xFFA8A1BA), Accent = Paint(0xFFF2B36B);
    /// <summary>For marks on <see cref="Warm"/>, where white is too faint.</summary>
    public static readonly IBrush Night = Paint(0xFF1B1827);
    public static readonly IBrush Inset = Paint(0x26FFFFFF), Hover = Paint(0x33F2B36B), Pressed = Paint(0x4DF2B36B);
    /// <summary>What the glass turns into when it is switched off.</summary>
    public static readonly IBrush Glow = Paint(0xFFFFE9CC);
    public static readonly IBrush Warm = Fade(0xFFE9A25A, 0xFFB8602A);
    // Reading matters more than seeing through, so the tint is strong.
    public static readonly IBrush Pane = Fade(0xE63A3450, 0xF01B1827), Edge = Fade(0x8CFFFFFF, 0x1FFFFFFF);

    public static Border Panel(Control child, Thickness padding, double radius) => new()
    {
        Child = child,
        Margin = new Thickness(Shadow),
        Padding = padding,
        CornerRadius = new CornerRadius(radius),
        Background = Pane,
        BorderBrush = Edge,
        BorderThickness = new Thickness(1),
        BoxShadow = BoxShadows.Parse("0 8 22 0 #80000000"),
    };

    private static readonly Cursor[] Hands = [new(StandardCursorType.Hand), new(StandardCursorType.Hand)];

    /// <summary>
    /// Shows a hand over something to click. His windows overlap, and Avalonia turns the pointer into an arrow whenever it leaves one of them,
    /// even when it is on another by then. So the hand is set again with every move, which takes a second one: setting the same does nothing.
    /// </summary>
    public static void Hand(Control control)
    {
        control.Cursor = Hands[0];
        control.PointerMoved += (_, _) => control.Cursor = Hands[control.Cursor == Hands[0] ? 1 : 0];
    }

    /// <summary>The one round button: an arrow that points up to send, and right for more.</summary>
    public static Border Arrow(double size, bool right, Action pressed)
    {
        var button = new Border
        {
            Width = size, Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = Warm,
            Child = new TextBlock
            {
                Text = right ? "\u2192" : "\u2191", FontSize = Math.Round(size * 0.53), FontWeight = FontWeight.Bold, Foreground = Night,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        Hand(button);
        button.PointerPressed += (_, e) => { e.Handled = true; pressed(); };
        return button;
    }

    /// <summary>A word to click. Acts when the button is let go on it, so that a wrong press can still be taken back.</summary>
    public static Border Button(string text, bool strong, Func<bool> ready, Action pressed)
    {
        var button = new Border
        {
            Height = 30,
            Padding = new Thickness(13, 0),
            CornerRadius = new CornerRadius(6),
            Background = Inset,
            BorderBrush = strong ? Accent : Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = text, FontSize = 14, Foreground = Text, VerticalAlignment = VerticalAlignment.Center },
        };
        Hand(button);
        var down = false;
        button.PointerEntered += (_, _) => button.Background = Hover;
        button.PointerExited += (_, _) => button.Background = Inset;
        button.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            down = ready() && e.GetCurrentPoint(button).Properties.IsLeftButtonPressed;
            if (down) button.Background = Pressed;
        };
        button.PointerReleased += (_, e) =>
        {
            var inside = new Rect(button.Bounds.Size).Contains(e.GetPosition(button));
            button.Background = inside ? Hover : Inset;
            if (down && inside) pressed();
            down = false;
        };
        return button;
    }

    /// <summary>Restyles every menu of the app by replacing the theme's own colours and sizes.</summary>
    public static void ApplyToMenus(IResourceDictionary resources)
    {
        resources["MenuFlyoutPresenterBackground"] = Fade(0xF03A3450, 0xF51B1827);
        resources["MenuFlyoutPresenterBorderBrush"] = Edge;
        resources["MenuFlyoutPresenterBorderThemeThickness"] = new Thickness(1);
        resources["MenuFlyoutPresenterThemePadding"] = new Thickness(6, 7);
        resources["OverlayCornerRadius"] = new CornerRadius(14);
        resources["MenuFlyoutItemThemePaddingNarrow"] = new Thickness(12, 7);
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            resources["MenuFlyoutItemForeground" + state] = Text;
            resources["MenuFlyoutSubItemChevron" + state] = Soft;
        }
        resources["MenuFlyoutSubItemChevronSubMenuOpened"] = Accent;
        resources["MenuFlyoutItemBackground"] = Brushes.Transparent;
        resources["MenuFlyoutItemBackgroundPointerOver"] = Hover;
        resources["MenuFlyoutItemBackgroundPressed"] = Pressed;
        resources["SystemControlForegroundBaseMediumLowBrush"] = Paint(0x2EFFFFFF);
        resources["ToolTipBackground"] = resources["MenuFlyoutPresenterBackground"];
        resources["ToolTipBorderBrush"] = Edge;
        resources["ToolTipForeground"] = Text;
        resources["MenuFlyoutSeparatorThemePadding"] = new Thickness(10, 5);
    }

    public static SolidColorBrush Paint(uint argb) => new(Color.FromUInt32(argb));

    private static LinearGradientBrush Fade(uint top, uint bottom) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromUInt32(top), 0), new GradientStop(Color.FromUInt32(bottom), 1) },
    };
}

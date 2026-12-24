using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Mruk.Core;

namespace Mruk.App;

/// <summary>
/// The quick tasks around him after a poke. Each one is a small window of its own, so that a click between them reaches what is behind.
/// </summary>
internal sealed class TaskBubbles
{
    /// <summary>In this order they go top left, bottom left, top right and bottom right.</summary>
    private static readonly (Trick Trick, string Name)[] Tasks =
        [(Trick.Weather, "Weather"), (Trick.Clock, "Time and date"), (Trick.Computer, "How is this Mac?"), (Trick.Decision, "Yes or no?")];

    /// <summary>Transparent space around each bubble for its shadow. Less than the space between two, so that none covers another.</summary>
    private const double Shadow = 14, Gap = 16;

    private readonly (Window Window, TaskFace Face)[] _bubbles;
    private Box _reach, _area;

    public TaskBubbles(Action<Trick> pressed) => _bubbles = [.. Tasks.Select(t =>
    {
        var face = new TaskFace(t.Trick, () => pressed(t.Trick)) { Margin = new Thickness(Shadow) };
        AutomationProperties.SetName(face, t.Name);
        ToolTip.SetTip(face, t.Name);
        return (new Window
        {
            Title = t.Name, Content = face, Width = TaskFace.Size + 2 * Shadow, Height = TaskFace.Size + 2 * Shadow,
            CanResize = false, Topmost = true, ShowInTaskbar = false, ShowActivated = false,
            WindowDecorations = WindowDecorations.None, TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent, WindowStartupLocation = WindowStartupLocation.Manual,
        }, face);
    })];

    public IEnumerable<Window> Windows => _bubbles.Select(b => b.Window);

    public bool IsPointerOver => _bubbles.Any(b => MacDesktop.IsPointerOver(b.Window));

    /// <param name="busy">The one he is finding something out for. It stays lit until he knows.</param>
    /// <param name="robot">Owns them. macOS raises his window with every click on him, and it would then lie over them and take their clicks.</param>
    public void Show(Window robot, Skin skin, Trick? busy)
    {
        foreach (var (window, face) in _bubbles)
        {
            (face.Skin, face.Busy) = (skin, face.Trick == busy);
            if (!window.IsVisible) window.Show(robot);
        }
        Place();
    }

    public void Hide()
    {
        foreach (var (window, _) in _bubbles) if (window.IsVisible) window.Hide();
    }

    public void Close()
    {
        foreach (var (window, _) in _bubbles) window.Close();
    }

    /// <param name="reach">As far as he stretches in any pose.</param>
    public void MoveTo(Box reach, Box area)
    {
        (_reach, _area) = (reach, area);
        if (_bubbles[0].Window.IsVisible) Place();
    }

    private void Place()
    {
        var scale = _bubbles[0].Window.DesktopScaling;
        var places = Snapping.Around(_reach, TaskFace.Size * scale, Gap * scale, 4 * scale, _area);
        foreach (var ((window, _), box) in _bubbles.Zip(places))
        {
            var position = new PixelPoint((int)Math.Round(box.X - Shadow * scale), (int)Math.Round(box.Y - Shadow * scale));
            if (window.Position != position) window.Position = position;
        }
    }
}

/// <summary>One bubble. The glass is the same for everyone; the icon is made of what the character is made of.</summary>
internal sealed class TaskFace : Control, ICustomHitTest
{
    public const double Size = 40;
    private const double Icon = 22;

    private static readonly IBrush Milk = Glass.Paint(0xFFFFF4E2), Halo = Glass.Paint(0x40FFC27A), Linen = Glass.Paint(0xFFF0EADC),
        Red = Glass.Paint(0xFFE07A6C), Blue = Glass.Paint(0xFF8FB0E0);
    private static readonly IBrush Flame = new RadialGradientBrush
    {
        Center = new RelativePoint(0.5, 0.8, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.5, 0.8, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.65, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.65, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromUInt32(0x80FFB050), 0), new GradientStop(Color.FromUInt32(0x00FFB050), 1) },
    };
    private static readonly BoxShadows Below = BoxShadows.Parse("0 4 10 0 #80000000");
    private static readonly Rect Face = new(0, 0, Size, Size), Inner = Face.Deflate(0.5);
    private static readonly Geometry Circle = new EllipseGeometry(Inner), Stepped = Geometry.Parse("M8.5 .5H31.5V4.5H35.5V8.5H39.5V31.5H35.5V35.5H31.5V39.5H8.5V35.5H4.5V31.5H.5V8.5H4.5V4.5H8.5Z");

    private readonly Action _pressed;
    private readonly Geometry _lines;
    private bool _down, _busy;
    private Skin _skin;

    public TaskFace(Trick trick, Action pressed)
    {
        (Trick, _pressed) = (trick, pressed);
        _lines = Geometry.Parse(Lines(trick));
        (Width, Height) = (Size, Size);
        Glass.Hand(this);
    }

    public Trick Trick { get; }

    public bool Busy
    {
        get => _busy;
        set { if (_busy != value) { _busy = value; InvalidateVisual(); } }
    }

    public Skin Skin
    {
        get => _skin;
        set { if (_skin != value) { _skin = value; InvalidateVisual(); } }
    }

    public bool HitTest(Point point) => (_skin == Skin.Piksel ? Stepped : Circle).FillContains(point);

    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); InvalidateVisual(); }

    // Acts when let go on it, like the word buttons.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        e.Handled = true;
        _down = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var act = _down && HitTest(e.GetPosition(this));
        _down = false;
        InvalidateVisual();
        if (act) _pressed();
    }

    public override void Render(DrawingContext context)
    {
        var pixels = _skin == Skin.Piksel;
        var shape = pixels ? Stepped : Circle;
        // Inside the steps, so that the shadow also fills their corners.
        context.DrawRectangle(null, null, pixels ? Face.Deflate(4) : Face, pixels ? 4 : Size / 2, pixels ? 4 : Size / 2, Below);
        context.DrawGeometry(Glass.Pane, new Pen(_busy ? Glass.Accent : Glass.Edge), shape);
        if (_skin == Skin.Ognik) context.DrawGeometry(Flame, null, shape);
        if (_down || _busy || IsPointerOver) context.DrawGeometry(_down || _busy ? Glass.Pressed : Glass.Hover, null, shape);

        if (pixels) { DrawPixels(context); return; }
        using var _ = context.PushTransform(Matrix.CreateScale(Icon / 24, Icon / 24) * Matrix.CreateTranslation((Size - Icon) / 2, (Size - Icon) / 2));
        switch (_skin)
        {
            case Skin.Ognik:
                context.DrawGeometry(null, Round(Halo, 6), _lines);
                context.DrawGeometry(null, Round(Milk, 2), _lines);
                Dot(Milk);
                break;
            case Skin.Zjawa:
                // A running stitch around the hem in her two threads, and the icon in linen.
                var hem = new Rect(-5, -5, 34, 34);
                context.DrawEllipse(null, new Pen(Red, 1.4, new DashStyle([2.4, 5.23], 0)), hem);
                context.DrawEllipse(null, new Pen(Blue, 1.4, new DashStyle([2.4, 5.23], 3.815)), hem);
                context.DrawGeometry(null, new Pen(Linen, 2.2, new DashStyle([2.3, 0.4], 0)), _lines);
                Dot(Linen);
                break;
            default:
                // Brass, with a rivet on each side.
                foreach (var (x, y) in new[] { (12.0, -5.2), (29.2, 12.0), (12.0, 29.2), (-5.2, 12.0) }) context.DrawEllipse(Glass.Accent, null, new Point(x, y), 1.1, 1.1);
                context.DrawGeometry(null, Round(Glass.Accent, 2), _lines);
                Dot(Glass.Accent);
                break;
        }
        // Of the question mark. Filled, so that stitches do not break it up.
        void Dot(IBrush brush) { if (Trick == Trick.Decision) context.DrawEllipse(brush, null, new Point(12, 19.4), 1.5, 1.5); }
    }

    private static Pen Round(IBrush brush, double width) => new(brush, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private void DrawPixels(DrawingContext context)
    {
        var rows = Pixels(Trick).Split('/');
        // Two points each, so that every pixel is sharp on every screen.
        var (left, top) = ((Size - 2 * rows[0].Length) / 2, (Size - 2 * rows.Length) / 2);
        for (var y = 0; y < rows.Length; y++)
        {
            // From his violet at the top to his coral, both lightened to be read on glass.
            byte Mix(int from, int to) => (byte)(from + (to - from) * y / (rows.Length - 1));
            var brush = new SolidColorBrush(Color.FromRgb(Mix(0xC3, 0xF7), Mix(0xA2, 0xAE), Mix(0xF2, 0x84)));
            for (var x = 0; x < rows[y].Length; x++)
                if (rows[y][x] == '#') context.FillRectangle(brush, new Rect(left + 2 * x, top + 2 * y, 2, 2));
        }
    }

    /// <summary>On a square of 24.</summary>
    private static string Lines(Trick trick) => trick switch
    {
        Trick.Weather => "M8 12a4 4 0 1 0 8 0a4 4 0 1 0-8 0M12 2.2V4.8M12 19.2V21.8M2.2 12H4.8M19.2 12H21.8M5.1 5.1L6.9 6.9M17.1 17.1L18.9 18.9M5.1 18.9L6.9 17.1M17.1 6.9L18.9 5.1",
        Trick.Clock => "M3.5 12a8.5 8.5 0 1 0 17 0a8.5 8.5 0 1 0-17 0M12 7V12L15.4 14",
        Trick.Computer => "M5 4H19A1.5 1.5 0 0 1 20.5 5.5V14.5A1.5 1.5 0 0 1 19 16H5A1.5 1.5 0 0 1 3.5 14.5V5.5A1.5 1.5 0 0 1 5 4ZM12 16V20M8 20H16",
        _ => "M8 8.2A4 4 0 1 1 13.9 11.7C12.6 12.5 12 13.2 12 14.8",
    };

    private static string Pixels(Trick trick) => trick switch
    {
        Trick.Weather => ".....#...../.#...#...#./..#.....#../....###..../...#####.../##.#####.##/...#####.../....###..../..#.....#../.#...#...#./.....#.....",
        Trick.Clock => "...#####.../..#.....#../.#...#...#./#....#....#/#....#....#/#....###..#/#.........#/#.........#/.#.......#./..#.....#../...#####...",
        Trick.Computer => "###########/#.........#/#.........#/#.........#/#.........#/#.........#/###########/.....#...../.....#...../..#######..",
        _ => "..#####../.##...##./.##...##./......##./.....##../....##.../....##.../........./....##.../....##...",
    };
}

using System.Diagnostics;
using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Mruk.Core;

namespace Mruk.App;

internal sealed class RobotWindow : Window
{
    private const double SnapDistance = 28;
    // Room for the aerial's glow when the robot hops.
    private const double Headroom = 14;
    /// <summary>How long a request stays up before he only waves. A poke brings it back.</summary>
    private const double AskSeconds = 120;
    private static readonly TimeSpan PeekPause = TimeSpan.FromMinutes(1);

    private readonly SessionTracker _tracker = new();
    private readonly Voice _voice = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly HookServer _server;
    private readonly Action _quit;
    private readonly RobotControl _robot;
    private readonly BubbleWindow _bubble = new();
    private readonly TaskBubbles _tasks;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _follow;

    private Settings _settings;
    private TimeSpan? _hideBubbleAt;
    private Drag? _drag;
    private bool _looking;
    private bool _thinking;
    private Conversation? _conversation;
    private readonly Reminders _reminders = new();
    private bool _ringing;
    private bool _poked;
    /// <summary>The bubble holds what a poke or a quick task brought up. A click elsewhere may only close that, never news.</summary>
    private bool _ownWords;
    /// <summary>Only there while he is open.</summary>
    private ClickOut? _clickOut;
    private int? _lastPhrase;
    private int _talk;
    private Trick? _lastTrick;
    private readonly Newest _finding = new();
    private Attachment? _attachment;
    private TimeSpan _lastFollowed;
    private TimeSpan? _peekHeard;
    private readonly Recall _recall = new();
    private readonly Approvals _approvals = new();
    private readonly UsageTracker _usage = new();
    /// <summary>The request in the bubble, and the ones that were clicked away.</summary>
    private Approval? _asking;
    private readonly HashSet<Guid> _setAside = [];
    private readonly Dictionary<Guid, string> _asked = [];
    private IReadOnlyList<BubbleLine> _warning = [];
    private readonly Held _held = new();
    private readonly Errands _errands = new();

    private sealed class Drag
    {
        public required (double X, double Y) Pointer;
        public required PixelPoint Window;
        public required IReadOnlyList<DesktopWindow> Windows;
        public bool Moved;
    }

    public RobotWindow(Settings settings, Action quit)
    {
        _settings = settings;
        _quit = quit;

        Title = "MRUK";
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _robot = new RobotControl { Margin = new Thickness(0, Headroom, 0, 0) };
        Content = _robot;
        _tasks = new TaskBubbles(t => Do(t));
        ApplySize();
        ContextMenu = BuildMenu();
        foreach (var window in new Window[] { this, _bubble }.Concat(_tasks.Windows))
            window.AddHandler(PointerPressedEvent, (_, _) => { if (MacDesktop.Button() is { } button) _clickOut?.Ours(button.Presses); }, RoutingStrategies.Tunnel);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000 / SkinPlayer.FramesPerSecond) };
        _timer.Tick += (_, _) => Tick();
        Tick();
        _timer.Start();

        _follow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _follow.Tick += (_, _) => FollowWindow();
        _follow.Start();

        _server = new HookServer(settings.Port, e =>
        {
            var alert = _tracker.Apply(e);
            if (e.Name == "SessionEnd") _usage.Forget(e.SessionId);
            Dispatcher.UIThread.Post(() =>
            {
                _errands.Apply(e);
                OnAlert(alert);
            });
        }, _approvals, reading =>
        {
            if (_usage.Apply(reading) is { Count: > 0 } warning) Dispatcher.UIThread.Post(() => _warning = warning);
        });

        Opened += (_, _) => { Place(); StartServer(); };
        PositionChanged += (_, _) => PlaceBubble();
        Closing += (_, _) =>
        {
            _follow.Stop();
            _bubble.Close();
            _tasks.Close();
            _server.Dispose();
            Speaker.CleanUp();
            (_settings with { X = Position.X, Y = Position.Y }).Save();
        };
    }

    /// <summary>How much larger than normal he is drawn.</summary>
    private double Zoom => _settings.DoubleSize ? 2 : 1;

    private void ApplySize()
    {
        (_robot.Width, _robot.Height) = (Skins.Width * Zoom, Skins.Height * Zoom);
        (Width, Height) = (_robot.Width, _robot.Height + Headroom);
    }

    private void StartServer()
    {
        try
        {
            _server.Start();
            Say("MRUK online. Mildly Rude, Unfailingly Kind. Mostly the first two.", 6);
        }
        catch (HttpListenerException)
        {
            Say($"Port {_settings.Port} is taken. Either I am already running, or something else got there first.", 60);
        }
    }

    private void OnAlert(Alert? alert)
    {
        // He was given that one, so its end is reported even when he is only to speak when needed.
        var own = alert is not null && _errands.IsLast(alert.SessionId) && _settings.Interruptions != Interruptions.Silent;
        if (alert is not null && (own || _settings.ShouldSpeak(alert.Mood)))
        {
            // A request with buttons goes first, and other news waits for it.
            if (_asking is null && NextRequest() is { } request) ShowRequest(request);
            if (_asking is null) ShowAlert(alert);
            else if (alert.Tool is null || _approvals.Open.All(a => a.SessionId != alert.SessionId)) _held.Add(alert);
            if (alert.Mood == Mood.Waiting) _recall.Called(_clock.Elapsed);
            if (Sounds.For(alert.Mood) is { } sound) Play(sound);
        }
        Tick();
    }

    /// <summary>A click on it goes to the session.</summary>
    private void ShowAlert(Alert alert)
    {
        var finished = alert.Mood == Mood.Done && _errands.IsLast(alert.SessionId);
        List<BubbleLine> lines = [.. finished ? BubbleText.Report(_voice.Say(alert, _settings with { Verbosity = 0 }), alert.Text) : BubbleText.Plain(_voice.Say(alert, _settings))];
        var spot = _tracker.SpotOf(alert.SessionId);
        if (spot is not null) lines.Add(new(LineKind.Hint, "Click to open the terminal"));
        Say(lines, alert.Mood == Mood.Waiting || finished ? 30 : 12, () =>
        {
            _recall.Answered();
            if (spot is not null) GoTo(spot, alert.Project);
        });
    }

    private async void GoTo(Spot? spot, string project)
    {
        switch (await MacDesktop.ShowAsync(spot))
        {
            case MacDesktop.Shown.Nothing:
                Say($"I do not know which window {project} is in.", 12);
                break;
            case MacDesktop.Shown.NotAllowed:
                Say("Terminal is in front, but I may not pick the window. Allow me in System Settings > Privacy & Security > Automation.", 25);
                break;
        }
    }

    private void Say(string text, double seconds) => Say(BubbleText.Plain(text), seconds);

    private void Say(IReadOnlyList<BubbleLine> lines, double seconds, Action? clicked = null, Action? more = null,
        IReadOnlyList<(string, bool, Action)>? choices = null)
    {
        _asking = null;
        _ownWords = false;
        _finding.Cancel();
        Hush();
        PlaceBubble();
        // Clicking the bubble away also means that he need not go on finding something out.
        _bubble.Say(lines, () => { _finding.Cancel(); clicked?.Invoke(); }, more, choices);
        _hideBubbleAt = _clock.Elapsed + TimeSpan.FromSeconds(seconds);
    }

    private Approval? NextRequest() => _approvals.Open.FirstOrDefault(a => !_setAside.Contains(a.Id));

    /// <summary>Shows the command, and whatever may be answered here.</summary>
    private void ShowRequest(Approval request)
    {
        if (!_asked.TryGetValue(request.Id, out var words))
            _asked[request.Id] = words = _voice.Say(new Alert(Mood.Waiting, request.Project, null, null), _settings);
        List<BubbleLine> lines = [.. BubbleText.Plain(words), .. request.Lines];
        if (request.Terminal is { } reason) lines.Add(new(LineKind.Hint, $"{reason} Allow it in the terminal."));
        if (_approvals.Open.Count - 1 is > 0 and var more) lines.Add(new(LineKind.Hint, $"{more} more after this."));

        List<(string, bool, Action)> choices = [("Deny", false, () => Decide(request, Answer.Deny)), ("Open terminal", request.Terminal is not null, () => Decide(request, Answer.Terminal))];
        if (request.Terminal is null) choices.Insert(0, ("Allow", true, () => Decide(request, Answer.Allow)));
        Say(lines, AskSeconds, () => { _asking = null; _setAside.Add(request.Id); _recall.Answered(); }, choices: choices);
        _asking = request;
    }

    private void Decide(Approval request, Answer answer)
    {
        _recall.Answered();
        _bubble.Hide();
        _asking = null;
        // Set aside, so that it is not shown again in the moment before it is gone.
        _setAside.Add(request.Id);
        var given = _approvals.Give(request.Id, answer);
        if (answer == Answer.Terminal) GoTo(_tracker.SpotOf(request.SessionId), request.Project);
        else if (given) _tracker.Answered(request.SessionId, request.Key);
        Tick();
    }

    /// <summary>Takes away a request that is gone, and brings up the next one when nothing else is being said.</summary>
    private void UpdateRequests()
    {
        var open = _approvals.Open;
        if (_asking is { } asking && open.All(a => a.Id != asking.Id))
        {
            _bubble.Hide();
            _asking = null;
        }
        if (open.Count == 0 && _asked.Count > 0) { _asked.Clear(); _setAside.Clear(); }
        if (_bubble.IsVisible || _looking) return;

        if (NextRequest() is { } next && _settings.ShouldSpeak(Mood.Waiting)) ShowRequest(next);
        else if (_held.Take(_tracker.Snapshot()) is { } news) ShowAlert(news);
        else if (_warning.Count > 0)
        {
            var warning = _warning;
            _warning = [];
            if (_settings.ShouldSpeak(Mood.Waiting)) Say(warning, 20);
        }
    }

    private void Tick()
    {
        if (_reminders.TakeDue() is { Count: > 0 } due)
        {
            _ringing = true;
            Say([.. due.Select(t => new BubbleLine(LineKind.Headline, t)), new BubbleLine(LineKind.Hint, "Click to dismiss")], 600, () => _ringing = false);
            _recall.Called(_clock.Elapsed);
            Play(Sound.Waiting);
        }

        if (ClickedOut()) Rest();

        // Stay while it is being read.
        if (_hideBubbleAt is { } at && _clock.Elapsed > at && !MacDesktop.IsPointerOver(_bubble) && !_tasks.IsPointerOver)
        {
            _ringing = false;
            if (_asking is { } unanswered) _setAside.Add(unanswered.Id);
            _asking = null;
            _bubble.Hide();
            _hideBubbleAt = null;
        }
        UpdateRequests();
        if (!_bubble.IsVisible && !_looking && _errands.IsOddlyQuiet())
            Say($"I hear nothing from {_errands.Last!.Project}. Claude Code may be asking something in its window. If not, my hooks are missing.", 25);
        if (!_looking && _conversation?.Expired == true) _conversation = null;

        var mood = _tracker.Overall();
        if ((_thinking || _finding.Trick is not null) && mood < Mood.Working) mood = Mood.Working;
        // A subagent can still be asking after its session has reported that it is finished.
        if (_ringing || _approvals.Open.Count > 0) mood = Mood.Waiting;
        if (_recall.IsDue(_clock.Elapsed, mood == Mood.Waiting)) Play(Sound.Waiting);
        if (!_bubble.IsVisible) Hush();
        // He stays open for as long as the bubble does.
        _poked &= _bubble.IsVisible;
        // A request has buttons of its own, and nothing else to click should be near them.
        if (_poked && _asking is null) _tasks.Show(this, _settings.Skin, _finding.Trick);
        else _tasks.Hide();
        if (_robot.Update(_settings.Skin, mood, _clock.Elapsed.TotalSeconds, _poked) is not { } stirred) return;
        // An alert has its own sound, so he does not also creak while opening up for it.
        if (stirred == Sound.Wake && mood != Mood.Working) return;
        // He peeks every 10 to 20 seconds. Hearing it every time would be too much.
        if (stirred == Sound.Peek)
        {
            if (_clock.Elapsed - _peekHeard < PeekPause) return;
            _peekHeard = _clock.Elapsed;
        }
        Play(stirred);
    }

    /// <summary>A click anywhere but on him, his bubbles or his menu. A request stays until it is answered.</summary>
    private bool ClickedOut()
    {
        if (!_poked || _asking is not null || MacDesktop.Button() is not { } button)
        {
            _clickOut = null;
            return false;
        }
        var over = _drag is not null || MacDesktop.IsPointerOver(this) || MacDesktop.IsPointerOver(_bubble) || _tasks.IsPointerOver;
        return (_clickOut ??= new()).Update(button.Presses, over, ContextMenu?.IsOpen == true);
    }

    /// <summary>He closes up at once. News that came in while he was open stays for its own time.</summary>
    private void Rest()
    {
        _poked = false;
        _clickOut = null;
        _finding.Cancel();
        if (!_ownWords) return;
        _bubble.Hide();
        _hideBubbleAt = null;
    }

    private void Play(Sound sound)
    {
        // An alert must not be talked over.
        if (Sounds.IsAlert(sound)) Hush();
        if (Sounds.MayPlay(sound, _settings.Sounds)) Speaker.Play(sound, _settings.Skin);
    }

    /// <summary>He talks in his own language, while his answer can be read.</summary>
    private void Talk()
    {
        if (!Babble.MayTalk(_settings.Speech, _settings.Sounds)) return;
        var phrase = Babble.Next(_settings.Speech, _lastPhrase, Random.Shared);
        _lastPhrase = phrase;
        var number = ++_talk;
        Speaker.Talk(_settings.Speech, _settings.Skin, phrase, movement => Dispatcher.UIThread.Post(() =>
        {
            if (number == _talk) _robot.Speak(movement);
        }));
    }

    /// <summary>An example of the voice that was just chosen.</summary>
    private void ShowVoice()
    {
        // A request must not disappear because of this.
        if (_asking is not null) return;
        if (_settings.Speech == Speech.Off) Say("I will keep my answers to the bubble.", 6);
        else if (!Babble.MayTalk(_settings.Speech, _settings.Sounds)) Say("Noted. You will hear it when Sounds is set to All.", 8);
        else
        {
            Say("This is my voice. I did not choose it.", 6);
            Talk();
        }
    }

    private void Hush()
    {
        _talk++;
        Speaker.Hush();
        _robot.Speak([]);
    }

    /// <summary>He opens up, reports the sessions and offers a trick.</summary>
    private void Poke()
    {
        Play(Sound.Poke);
        _ringing = false;
        _recall.Answered();
        // An open request comes first. Poke again for the report.
        if (_asking is null && _approvals.Open is [var request, ..])
        {
            _setAside.Remove(request.Id);
            ShowRequest(request);
        }
        else Report();
        _poked = true;
        Tick();
    }

    /// <summary>What every session is doing, and how much is used.</summary>
    private void Report()
    {
        if (_asking is { } asking) _setAside.Add(asking.Id);
        var sessions = _tracker.Snapshot();
        List<BubbleLine> lines = [.. sessions.Take(5).Select(s => new BubbleLine(LineKind.Text,
            $"{s.Project}: {s.Mood.ToString().ToLowerInvariant()}, {(int)(DateTimeOffset.UtcNow - s.Since).TotalMinutes} min"
            + (_usage.Context(s.Id) is { } context ? $", context {UsageTracker.Percent(context)}" : ""))
            { Pressed = s.Spot is null ? null : () => GoTo(s.Spot, s.Project) })];
        if (lines.Count == 0) lines.Add(new(LineKind.Text, "No sessions. Nobody needs anything. Suspicious."));
        if (lines.Any(l => l.Pressed is not null)) lines.Add(new(LineKind.Hint, "Click a session to open its terminal"));
        Say([.. lines, .. _usage.Meters()], 10, more: Surprise);
        _ownWords = true;
        _tracker.Acknowledge();
    }

    /// <summary>The arrow: one of the quick tasks, at random.</summary>
    private void Surprise()
    {
        Do(QuickTasks.Surprise(_lastTrick, _looking, _settings.City is not null, Random.Shared));
    }

    private void Do(Trick trick)
    {
        _lastTrick = trick;
        _ringing = false;
        _recall.Answered();
        switch (trick)
        {
            case Trick.Clock: Tell(QuickTasks.Clock(DateTime.Now)); break;
            case Trick.Decision: Tell([new(LineKind.Headline, QuickTasks.Decide(Random.Shared)), new(LineKind.Text, "To whatever you were wondering.")]); break;
            case Trick.Computer: FindOut(trick, QuickTasks.ComputerAsync); break;
            case Trick.Weather when _settings.City is { } city: FindOut(trick, () => ForecastAsync(city)); break;
            case Trick.Weather when _looking: Tell(BubbleText.Plain("One question at a time. Ask me for the weather after this one.")); break;
            case Trick.Weather:
                Attend(async () =>
                {
                    if (await ChooseCityAsync() is { } city) FindOut(trick, () => ForecastAsync(city));
                });
                break;
        }
    }

    /// <summary>The answer to a quick task. He stays open for another one.</summary>
    private void Tell(IReadOnlyList<BubbleLine> lines)
    {
        Say(lines, 20, more: Surprise);
        _ownWords = true;
        Talk();
        _poked = true;
        Tick();
    }

    /// <summary>For answers that take a moment. Whatever is clicked or said in the meantime wins, and this one is dropped.</summary>
    private async void FindOut(Trick trick, Func<Task<IReadOnlyList<BubbleLine>>> work)
    {
        if (_finding.Start(trick) is not { } number) return;
        // Keep the bubble until then.
        _hideBubbleAt = _clock.Elapsed + TimeSpan.FromSeconds(20);
        Tick();
        IReadOnlyList<BubbleLine> lines;
        try { lines = await work(); }
        catch (VisionException e) { lines = BubbleText.Plain(e.Message); }
        // async void: anything that escapes would close the app.
        catch (Exception e) { lines = BubbleText.Plain($"That did not work. {e.Message}"); }
        if (!_finding.Finish(number)) return;
        Tell(lines);
    }

    private static async Task<IReadOnlyList<BubbleLine>> ForecastAsync(Place city)
    {
        try { return await QuickTasks.WeatherAsync(city); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { throw new VisionException("I cannot reach the weather service."); }
    }

    // A click is a poke; moving more than a few pixels drags the robot.
    // The drag is done here, not by the system, so it can snap while moving.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _drag = new Drag { Pointer = PointerOnDesktop(e), Window = Position, Windows = _settings.Sticky ? MacDesktop.Windows() : [] };
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag is not { } drag) return;

        var pointer = PointerOnDesktop(e);
        var (dx, dy) = (pointer.X - drag.Pointer.X, pointer.Y - drag.Pointer.Y);
        if (!drag.Moved && Math.Abs(dx) + Math.Abs(dy) < 5) return;
        drag.Moved = true;

        var robot = Visible(new PixelPoint(drag.Window.X + (int)Math.Round(dx), drag.Window.Y + (int)Math.Round(dy)));
        var (x, y, attachment) = Snapping.Snap(robot, AreaAt(pointer.X, pointer.Y), drag.Windows, _settings.Sticky ? SnapDistance * DesktopScaling : 0);
        _attachment = attachment;
        MoveVisibleTo(x, y);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag is not { } drag) return;
        _drag = null;
        if (!drag.Moved) Poke();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = null;
    }

    private void FollowWindow()
    {
        if (_attachment is not { } to || _drag is not null) return;
        // Missing means closed, minimised or on another Space: stay put, and rejoin it if it returns.
        if (MacDesktop.Windows().FirstOrDefault(w => w.Id == to.WindowId) is { } window)
        {
            var before = Position;
            var area = AreaAt(window.Bounds.CenterX, window.Bounds.CenterY);
            var (x, y) = Snapping.Follow(Visible(Position), to, window.Bounds, area);
            MoveVisibleTo(x, y);
            if (Position != before) _lastFollowed = _clock.Elapsed;
        }
        // Smooth while the window is moving, cheap otherwise.
        var moving = _lastFollowed > TimeSpan.Zero && _clock.Elapsed - _lastFollowed < TimeSpan.FromSeconds(1);
        var interval = TimeSpan.FromMilliseconds(moving ? 16 : 150);
        if (_follow.Interval != interval) _follow.Interval = interval;
    }

    private (double X, double Y) PointerOnDesktop(PointerEventArgs e)
    {
        if (MacDesktop.Pointer() is { } pointer) return pointer;
        var point = this.PointToScreen(e.GetPosition(this));
        return (point.X, point.Y);
    }

    /// <summary>The drawn robot, in desktop coordinates, for a given window position.</summary>
    private Box Visible(PixelPoint window)
    {
        var (v, scale) = (Skins.Visible(_settings.Skin), Zoom * DesktopScaling);
        return new Box(window.X + v.X * scale, window.Y + v.Y * scale + Headroom * DesktopScaling, v.W * scale, v.H * scale);
    }

    private void MoveVisibleTo(double x, double y)
    {
        var (v, scale) = (Skins.Visible(_settings.Skin), Zoom * DesktopScaling);
        var position = new PixelPoint((int)Math.Round(x - v.X * scale), (int)Math.Round(y - v.Y * scale - Headroom * DesktopScaling));
        if (Position != position) Position = position;
    }

    private Box AreaAt(double x, double y)
    {
        var point = new PixelPoint((int)x, (int)y);
        var screen = Screens.All.FirstOrDefault(s => s.Bounds.Contains(point)) ?? Screens.Primary ?? Screens.All[0];
        var a = screen.WorkingArea;
        return new Box(a.X, a.Y, a.Width, a.Height);
    }

    private void PlaceBubble()
    {
        var robot = Visible(Position);
        var area = AreaAt(robot.CenterX, robot.CenterY);
        // Twice as large, he also bobs twice as far.
        var room = _settings.DoubleSize ? 10 * DesktopScaling : 0;
        _bubble.MoveTo(robot with { Y = robot.Y - room, H = robot.H + 2 * room }, area);
        var (left, right) = Skins.Reach(_settings.Skin);
        var scale = Zoom * DesktopScaling;
        _tasks.MoveTo(robot with { X = Position.X + left * scale, W = (right - left) * scale }, area);
    }

    private void Place()
    {
        var saved = _settings is { X: { } x, Y: { } y } ? Visible(new PixelPoint(x, y)) : default(Box?);
        if (saved is { } s && Screens.All.Any(k => k.Bounds.Contains(new PixelPoint((int)s.CenterX, (int)s.CenterY))))
        {
            var box = Snapping.Clamp(s, AreaAt(s.CenterX, s.CenterY));
            MoveVisibleTo(box.X, box.Y);
            return;
        }
        if (Screens.Primary is not { } screen) return;
        var a = screen.WorkingArea;
        var robot = Visible(Position);
        MoveVisibleTo(a.X + a.Width - robot.W, a.Y + a.Height - robot.H);
    }

    /// <summary>His window: the one he sticks to, or else the front window behind him.</summary>
    private DesktopWindow? HisWindow()
    {
        var windows = MacDesktop.Windows();
        var robot = Visible(Position);
        return windows.FirstOrDefault(w => w.Id == _attachment?.WindowId)
            ?? windows.FirstOrDefault(w => w.Bounds.Contains(robot.CenterX, robot.CenterY));
    }

    private enum Target { Window, Screen, Selection }

    private void Look(Target target) => Attend(async () =>
    {
        if (!OperatingSystem.IsMacOS()) throw new VisionException("I can only look at screens on a Mac.");
        if (!MacDesktop.MayCaptureScreen())
            throw new VisionException("I need Screen Recording permission. Allow it in System Settings > Privacy & Security, then restart me.");

        var window = target == Target.Window ? HisWindow() ?? throw new VisionException("There is no window here. Put me on one first.") : null;

        // Taken before the question appears, and after the menu has closed.
        await Task.Delay(400);
        var picture = target switch
        {
            Target.Window => await Screenshot.OfWindowAsync(window!.Id),
            Target.Screen => await Screenshot.OfScreenAsync(CurrentScreen()),
            _ => await Screenshot.OfSelectionAsync(),
        };
        if (picture is null) return;

        var settings = _settings;
        var conversation = new Conversation(picture, settings.Eyes, () => settings.Eyes == Eyes.Claude
            ? new ClaudeVision(settings.ClaudePath, settings.ClaudeModel)
            : new VisionClient(settings.OllamaUrl, settings.VisionModel));

        var subject = target switch { Target.Window => "this window", Target.Screen => "this screen", _ => "this part" };
        if (await AskAsync($"What do you want to know about {subject}? Leave it empty for a summary.", conversation.Note) is not { } question) return;
        _conversation = conversation;
        await AnswerAsync(conversation, question);
    });

    private void FollowUp() => Attend(async () =>
    {
        if (_conversation is not { Expired: false } conversation) throw new VisionException("Show me something first.");
        var question = await AskAsync("What else do you want to know about the same picture?", conversation.Note);
        if (!string.IsNullOrWhiteSpace(question)) await AnswerAsync(conversation, question);
    });

    private Task<string?> AskAsync(string label, string? note = null)
    {
        _bubble.Hide();
        _asking = null;
        _finding.Cancel();
        var robot = Visible(Position);
        return AskWindow.AskAsync(label, note, robot, AreaAt(robot.CenterX, robot.CenterY), () => Play(Sound.LightsOut));
    }

    /// <summary>Null when he gets no answer.</summary>
    private async Task<Place?> ChooseCityAsync()
    {
        var name = await AskAsync("Which city?", "The name is sent to Open-Meteo, a weather service.");
        if (string.IsNullOrWhiteSpace(name)) return null;
        _thinking = true;
        Place? city;
        try { city = await QuickTasks.FindPlaceAsync(name); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { throw new VisionException("I cannot reach the weather service."); }
        if (city is null) throw new VisionException($"I do not know a place called {name.Trim()}.");
        Update(_settings with { City = city });
        return city;
    }

    private void ChangeCity() => Attend(async () =>
    {
        if (await ChooseCityAsync() is { } city) Say(await ForecastAsync(city), 30);
    });

    // ---- Tasks for Claude Code. Only the menu leads here.

    private void Hand(string folder) => Attend(async () =>
    {
        if (!OperatingSystem.IsMacOS()) throw new VisionException("I can only open a Terminal window on a Mac.");
        if (Errands.Refusal(folder) is { } refusal) throw new VisionException(refusal);
        ThrowIfBusy();
        var claude = await ClaudeVision.FindAsync(_settings.ClaudePath) ?? throw new VisionException(ClaudeVision.NotFound);
        var request = await AskAsync($"What should Claude do in {Path.GetFileName(folder)}?", Errands.Note(folder));
        if (string.IsNullOrWhiteSpace(request)) return;
        ThrowIfBusy();
        if (!await MacDesktop.OpenInTerminalAsync(_errands.Prepare(claude, folder, request)))
        {
            _errands.Forget();
            throw new VisionException("I could not open a Terminal window.");
        }
        Say($"Handed over to Claude in {Path.GetFileName(folder)}. I will tell you how it ends.", 8);
    });

    private void ThrowIfBusy()
    {
        if (_errands.IsBusy(_tracker.Snapshot())) throw new VisionException($"One task at a time. {_errands.Last!.Project} is not finished yet.");
    }

    private void AddFolder() => Attend(async () =>
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Where may I start Claude Code?" });
        if (picked is not [var one, ..] || one.TryGetLocalPath() is not { } path) return;
        path = Path.TrimEndingDirectorySeparator(path);
        if (Errands.Refusal(path) is { } refusal) throw new VisionException(refusal);
        if (!_settings.TaskFolders.Contains(path)) Update(_settings with { TaskFolders = [.. _settings.TaskFolders, path] });
        Say($"{Path.GetFileName(path)} is on the list. Right-click me to give Claude a task there.", 10);
    });

    private void Remind(int minutes) => Attend(async () =>
    {
        if (await AskAsync($"What should I say in {minutes} minutes?", "Leave it empty for a plain timer.") is not { } text) return;
        var at = _reminders.Add(TimeSpan.FromMinutes(minutes), text).ToLocalTime();
        Say($"Noted. {at:HH:mm}. I have nowhere else to be.", 6);
    });

    /// <summary>Quits, and has the shell start him again once this process has let go of the port.</summary>
    private void Restart()
    {
        if (Environment.ProcessPath is not { } program) return;
        try
        {
            const string bundle = ".app/Contents/MacOS/";
            var at = program.IndexOf(bundle, StringComparison.Ordinal);
            if (OperatingSystem.IsWindows())
                Process.Start("cmd", ["/c", "timeout /t 2 /nobreak >nul & start \"\" \"" + program + "\""]);
            else if (at > 0)
                // Opened as an app, so macOS keeps treating it as one, permissions included.
                Process.Start("/bin/sh", ["-c", Wait + "exec /usr/bin/open \"$1\"", $"{Environment.ProcessId}", program[..(at + 4)]]);
            else
                Process.Start("/bin/sh", ["-c", Wait + "exec \"$1\"", $"{Environment.ProcessId}", program]);
            _quit();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Say("I could not restart myself. Quit me and open me again.", 15);
        }
    }

    private const string Wait = "while kill -0 \"$0\" 2>/dev/null; do sleep 0.2; done; ";

    private void CancelReminders()
    {
        var count = _reminders.Count;
        _reminders.Clear();
        Say(count == 0 ? "There is nothing to cancel." : $"Cancelled {count}. Time is an illusion anyway.", 6);
    }

    private async Task AnswerAsync(Conversation conversation, string question)
    {
        Say("Looking. This may take a moment.", 300);
        _thinking = true;
        Tick();
        var answer = await conversation.AskAsync(question);
        Say([.. BubbleText.Answer(answer), new BubbleLine(LineKind.Hint, "Click to ask more")], 90, FollowUp);
    }

    /// <summary>One look at a time. Problems are said out loud.</summary>
    private async void Attend(Func<Task> work)
    {
        if (_looking) return;
        _looking = true;
        try
        {
            await work();
        }
        catch (VisionException e)
        {
            Say(e.Message, 25);
        }
        catch (Exception e)
        {
            // async void: anything that escapes would close the app.
            Say($"That did not work. {e.Message}", 25);
        }
        finally
        {
            _looking = _thinking = false;
            Tick();
        }
    }

    private Box CurrentScreen()
    {
        var robot = Visible(Position);
        var point = new PixelPoint((int)robot.CenterX, (int)robot.CenterY);
        var b = (Screens.All.FirstOrDefault(s => s.Bounds.Contains(point)) ?? Screens.All[0]).Bounds;
        return new Box(b.X, b.Y, b.Width, b.Height);
    }

    private void Update(Settings settings)
    {
        var before = Visible(Position);
        var changed = settings.Skin != _settings.Skin;
        var changedSounds = settings.Sounds != _settings.Sounds;
        var changedSpeech = settings.Speech != _settings.Speech;
        _settings = settings;
        // An example of what is on now.
        if (changedSounds) Play(settings.Sounds == SoundLevel.Alerts ? Sound.Waiting : Sound.Poke);
        if (!_settings.Sticky) _attachment = null;
        ApplySize();
        var after = Visible(Position);
        if (after != before)
        {
            // The window takes its new size now, so that it cannot move him afterwards.
            UpdateLayout();
            var box = Snapping.Resize(before, after.W, after.H, AreaAt(before.CenterX, before.CenterY));
            MoveVisibleTo(box.X, box.Y);
            if (_attachment is { } to)
            {
                _attachment = to with { Along = to.Along + (to.Side is Side.Top or Side.Bottom ? box.X - before.X : box.Y - before.Y) };
                FollowWindow();
            }
            // His window can be in the same place as before.
            PlaceBubble();
        }
        _settings.Save();
        ContextMenu = BuildMenu();
        if (changedSpeech) ShowVoice();
        if (!changed) return;
        // The new one starts at rest. His quick tasks come with the next click.
        _poked = false;
        Tick();
        Say([new(LineKind.Headline, $"{settings.Skin}."), new(LineKind.Text, Skins.Meaning(settings.Skin) + ".")], 8);
    }

    private ContextMenu BuildMenu()
    {
        MenuItem Item(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            return item;
        }
        MenuItem Choices<T>(string header, T current, (string Label, T Value)[] options, Func<T, Settings> apply)
        {
            // The current value is in the name, and ticked in the list.
            var parent = new MenuItem { Header = $"{header}: {options.FirstOrDefault(o => Equals(o.Value, current)).Label ?? $"{current}"}" };
            foreach (var (label, value) in options)
            {
                var item = Item(label, () => Update(apply(value)));
                item.Icon = new TextBlock { Text = Equals(value, current) ? "\u2713" : " ", FontSize = 13, Foreground = Glass.Accent };
                parent.Items.Add(item);
            }
            return parent;
        }
        (string, int)[] levels = [("0%", 0), ("30%", 30), ("60%", 60), ("90%", 90), ("100%", 100)];

        var menu = new ContextMenu();
        menu.Items.Add(Item("Look at this window", () => Look(Target.Window)));
        menu.Items.Add(Item("Look at the screen", () => Look(Target.Screen)));
        menu.Items.Add(Item("Select what to look at", () => Look(Target.Selection)));
        menu.Items.Add(Item("Ask more about it", FollowUp));
        menu.Items.Add(new Separator());
        var hand = new MenuItem { Header = "Give Claude a task in" };
        // An underscore would mark a shortcut key.
        foreach (var folder in _settings.TaskFolders) hand.Items.Add(Item(Path.GetFileName(folder).Replace("_", "__"), () => Hand(folder)));
        if (_settings.TaskFolders.Count > 0) hand.Items.Add(new Separator());
        hand.Items.Add(Item("Add a folder...", AddFolder));
        if (_settings.TaskFolders.Count > 0)
        {
            var remove = new MenuItem { Header = "Remove a folder" };
            foreach (var folder in _settings.TaskFolders)
                remove.Items.Add(Item(Path.GetFileName(folder).Replace("_", "__"), () => Update(_settings with { TaskFolders = [.. _settings.TaskFolders.Where(f => f != folder)] })));
            hand.Items.Add(remove);
        }
        menu.Items.Add(hand);
        var remind = new MenuItem { Header = "Remind me in" };
        foreach (var minutes in new[] { 5, 10, 25, 60 }) remind.Items.Add(Item($"{minutes} minutes", () => Remind(minutes)));
        remind.Items.Add(new Separator());
        remind.Items.Add(Item("Cancel all", CancelReminders));
        menu.Items.Add(remind);
        menu.Items.Add(new Separator());
        var settings = new MenuItem { Header = "Settings" };
        settings.Items.Add(Choices("Look with", _settings.Eyes, [("Claude", Eyes.Claude), ("Local model", Eyes.Local)], v => _settings with { Eyes = v }));
        settings.Items.Add(Item("City: " + (_settings.City?.Name ?? "not set"), ChangeCity));
        settings.Items.Add(Choices("Skin", _settings.Skin, [.. Enum.GetValues<Skin>().Select(s => ($"{s}", s))], v => _settings with { Skin = v }));
        settings.Items.Add(Choices("Size", _settings.DoubleSize, [("Normal", false), ("Double", true)], v => _settings with { DoubleSize = v }));
        settings.Items.Add(Choices("Sarcasm", _settings.Sarcasm, levels, v => _settings with { Sarcasm = v }));
        settings.Items.Add(Choices("Verbosity", _settings.Verbosity, [("Short", 0), ("With details", 50)], v => _settings with { Verbosity = v }));
        settings.Items.Add(Choices("Interruptions", _settings.Interruptions,
            [("Silent", Interruptions.Silent), ("Only when I am needed", Interruptions.NeedsMe), ("Everything", Interruptions.Everything)],
            v => _settings with { Interruptions = v }));
        settings.Items.Add(Choices("Sounds", _settings.Sounds, [("All", SoundLevel.All), ("Alerts only", SoundLevel.Alerts), ("Off", SoundLevel.Off)], v => _settings with { Sounds = v }));
        settings.Items.Add(Choices("Voice", _settings.Speech, [("Voice 1", Speech.Voice1), ("Synth voice 1", Speech.Synth1), ("Synth voice 2", Speech.Synth2), ("Off", Speech.Off)], v => _settings with { Speech = v }));
        settings.Items.Add(Choices("Stick to edges", _settings.Sticky, [("On", true), ("Off", false)], v => _settings with { Sticky = v }));
        menu.Items.Add(settings);
        menu.Items.Add(Item("Restart", Restart));
        menu.Items.Add(Item("Quit", _quit));
        return menu;
    }
}

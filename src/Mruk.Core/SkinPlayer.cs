namespace Mruk.Core;

/// <summary>
/// Chooses the next picture of a character. They all have the same clips. Every state has a loop. To change state he finishes the loop at
/// speed, goes through his open standing pose, and enters the next one, so nothing ever jumps.
/// </summary>
public sealed class SkinPlayer(Random? random = null)
{
    public const int FramesPerSecond = 20;

    /// <summary>Pictures per clip. Must match CLIPS in art/kasztan/poses.py and art/ghosts/rig.py.</summary>
    public static readonly IReadOnlyDictionary<string, int> Clips = new Dictionary<string, int>
    {
        ["idle"] = 40, ["peek"] = 56, ["unfold"] = 26,
        ["work_in"] = 11, ["work"] = 48, ["wait_in"] = 10, ["wait"] = 48,
        ["done_in"] = 11, ["done"] = 40, ["fail_in"] = 16, ["fail"] = 48,
    };

    private enum Step { Loop, Leave, Enter }

    /// <summary>What he can settle in. Open is the open standing pose that all the others pass through.</summary>
    private enum Pose { Closed, Open, Working, Waiting, Done, Failed }

    private const string Stand = "stand";
    private static readonly string Standing = $"unfold-{Clips["unfold"] - 1:00}";

    private readonly Random _random = random ?? Random.Shared;
    private Pose _pose;
    private Step _step = Step.Loop;
    private string _clip = "idle";
    private double _at;
    private bool _backwards;
    private int _untilPeek = 3;

    /// <summary>What he began by himself during the last step, if anything. Opening up after a poke does not count.</summary>
    public Sound? Stirred { get; private set; }

    public string Frame
    {
        get
        {
            if (_clip == Stand) return Standing;
            var count = Clips[_clip];
            var i = Math.Clamp((int)_at, 0, count - 1);
            return $"{_clip}-{(_backwards ? count - 1 - i : i):00}";
        }
    }

    /// <param name="open">He has been poked: stay unfolded when there is nothing else to do.</param>
    public void Advance(double seconds, Mood mood, bool open = false)
    {
        var target = mood switch
        {
            Mood.Working => Pose.Working, Mood.Waiting => Pose.Waiting, Mood.Done => Pose.Done, Mood.Failed => Pose.Failed,
            _ => open ? Pose.Open : Pose.Closed,
        };
        // After the computer has slept, carry on instead of racing through the missed time.
        // A poke is answered faster than a change of state, because someone is watching.
        var poked = _pose == Pose.Closed && target == Pose.Open;
        var hurry = _step switch { Step.Loop when target != _pose => poked ? 6 : 3, Step.Leave when poked => 1.6, _ => 1 };
        Stirred = null;
        _at += Math.Clamp(seconds, 0, 0.25) * FramesPerSecond * hurry;
        while (_at >= Length(_clip))
        {
            _at -= Length(_clip);
            Next(target);
        }
    }

    private static int Length(string clip) => clip == Stand ? 1 : Clips[clip];

    private void Next(Pose target)
    {
        switch (_step)
        {
            case Step.Loop when target == _pose:
                _clip = _pose == Pose.Closed && --_untilPeek <= 0 ? "peek" : Loop(_pose);
                if (_clip != "peek") break;
                _untilPeek = _random.Next(4, 9);
                Stirred = Sound.Peek;
                break;
            case Step.Loop when _pose != Pose.Open:
                if (_pose == Pose.Closed && target != Pose.Open) Stirred = Sound.Wake;
                Play(Step.Leave, Entry(_pose), backwards: _pose != Pose.Closed);
                break;
            case Step.Loop or Step.Leave when target != Pose.Open:
                _pose = target;
                Play(Step.Enter, Entry(_pose), backwards: _pose == Pose.Closed);
                break;
            case Step.Leave:
                _pose = Pose.Open;
                Play(Step.Loop, Stand, backwards: false);
                break;
            default:
                Play(Step.Loop, Loop(_pose), backwards: false);
                break;
        }
    }

    private void Play(Step step, string clip, bool backwards) => (_step, _clip, _backwards) = (step, clip, backwards);

    private static string Loop(Pose pose) => pose switch
    {
        Pose.Working => "work", Pose.Waiting => "wait", Pose.Done => "done", Pose.Failed => "fail", Pose.Open => Stand, _ => "idle",
    };

    // Unfolding runs from closed to standing; the others run from standing to their loop.
    private static string Entry(Pose pose) => pose == Pose.Closed ? "unfold" : Loop(pose) + "_in";
}

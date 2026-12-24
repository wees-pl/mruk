namespace Mruk.Core;

/// <summary>MRUK's lines. {0} is the project name.</summary>
public sealed class Voice(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private string? _last;

    private static readonly Dictionary<Mood, (string Plain, string[] Dry)> Lines = new()
    {
        [Mood.Waiting] = ("{0} needs your approval.",
        [
            "{0} needs a yes or a no. I am not allowed to guess.",
            "{0} has stopped. It is waiting for you. So am I, technically.",
            "A decision is required in {0}. Yours, regrettably.",
            "{0} is asking permission. Very polite. Very stuck.",
        ]),
        [Mood.Done] = ("{0} is finished.",
        [
            "{0} is finished. Try to look surprised.",
            "{0} says it is done. You may want to check that.",
            "Done in {0}. I supervised. From a distance.",
            "{0} finished while you were doing whatever that was.",
        ]),
        [Mood.Failed] = ("{0} stopped with an error.",
        [
            "{0} fell over. I heard the thud.",
            "{0} has failed. On the bright side, it was quick.",
            "Something broke in {0}. It was not me. I have no arms.",
        ]),
    };

    public string Say(Alert alert, Settings settings)
    {
        var (plain, dry) = Lines[alert.Mood];
        var template = plain;
        if (_random.Next(100) < settings.Sarcasm)
        {
            var fresh = dry.Where(l => l != _last).ToArray();
            template = _last = fresh[_random.Next(fresh.Length)];
        }

        var text = template.Replace("{0}", alert.Project);
        if (settings.Verbosity < 50) return text;
        if (alert.Tool is not null) return $"{text}\nTool: {alert.Tool}";
        return string.IsNullOrWhiteSpace(alert.Detail) ? text : $"{text}\n{alert.Detail}";
    }
}

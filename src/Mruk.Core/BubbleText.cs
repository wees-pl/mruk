using System.Text.RegularExpressions;

namespace Mruk.Core;

public enum LineKind { Headline, Point, Code, Text, Hint, Meter }

/// <param name="Value">For a meter: how full it is, from 0 to 100.</param>
/// <param name="Aside">For a meter: a remark at the end of the line.</param>
public sealed record BubbleLine(LineKind Kind, string Text, double Value = 0, string? Aside = null)
{
    /// <summary>What a click on this line does, instead of a click on the bubble.</summary>
    public Action? Pressed { get; init; }

    /// <summary>The text cut at `backticks`, so that commands and names can be shown differently.</summary>
    public IEnumerable<(string Text, bool Code)> Parts() =>
        Text.Split('`').Select((t, i) => (t, i % 2 == 1)).Where(p => p.t.Length > 0);
}

/// <summary>Turns text into short lines that can be read at a glance.</summary>
public static partial class BubbleText
{
    private const int MostLines = 7, LongestLine = 220;

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[\p{Lu}`""])")] private static partial Regex SentenceEnd();
    [GeneratedRegex(@"^([-*•]|\d+[.)])\s+")] private static partial Regex Marker();

    /// <summary>An alert: shown as it was written.</summary>
    public static IReadOnlyList<BubbleLine> Plain(string text) =>
        [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => new BubbleLine(LineKind.Text, l))];

    /// <summary>The end of a task: his own words, then up to three points of what Claude said.</summary>
    public static IReadOnlyList<BubbleLine> Report(string words, string? text) =>
        [new(LineKind.Headline, words), .. Answer(text ?? "").Where(l => l.Kind != LineKind.Hint).Take(3)
            .Select(l => l.Kind == LineKind.Code ? l : l with { Kind = LineKind.Point })];

    /// <summary>An answer: a headline, then points. A model that wrote one paragraph gets it cut into sentences.</summary>
    public static IReadOnlyList<BubbleLine> Answer(string text)
    {
        var lines = text.Replace("**", "").Split('\n').Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("```")).ToList();
        if (lines.Count == 1)
        {
            var sentences = SentenceEnd().Split(lines[0]);
            lines = [sentences[0], .. sentences.Skip(1).Select(s => "- " + s)];
        }

        var result = new List<BubbleLine>();
        foreach (var line in lines.Take(MostLines))
        {
            var isPoint = Marker().IsMatch(line);
            var body = Marker().Replace(line, "").TrimStart('#', ' ');
            if (body.Length > LongestLine) body = body[..(LongestLine - 3)].TrimEnd() + "...";
            var isCode = body.Length > 2 && body[0] == '`' && body[^1] == '`' && body.Count(c => c == '`') == 2;
            result.Add(isCode ? new(LineKind.Code, body.Trim('`'))
                : new(result.Count == 0 ? LineKind.Headline : isPoint ? LineKind.Point : LineKind.Text, body));
        }
        if (lines.Count > MostLines) result.Add(new(LineKind.Hint, "There is more. Ask me about it."));
        return result;
    }
}

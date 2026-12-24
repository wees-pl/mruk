using System.Text.Json;

namespace Mruk.Core;

public enum Answer { Allow, Deny, Terminal }

/// <summary>A permission request that Claude Code is waiting on, with everything the bubble shows about it.</summary>
/// <param name="Terminal">Why it can only be allowed in the terminal, or null when the bubble may allow it.</param>
/// <param name="Agent">Asked by a subagent. Claude Code then shows its own prompt only after MRUK has answered.</param>
public sealed record Approval(string SessionId, string Project, string Tool, string Key,
    IReadOnlyList<BubbleLine> Lines, string? Terminal, bool Agent)
{
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>Hidden folders and files hold settings, keys and hooks.</summary>
    private const string Settings = "It touches a hidden file or folder.", Away = "It is outside the project folder.",
        Overwrites = "It replaces a file that already exists.", Unknown = "I only know how to show commands, files and web pages.";

    /// <param name="from">How Claude Code was started. Runs without a terminal have nobody to ask.</param>
    public static Approval? TryParse(string json, string? from)
    {
        if (from?.StartsWith("sdk") == true) return null;
        if (HookEvent.TryParse(json) is not { Name: "PermissionRequest", ToolName: { } tool, ToolKey: { } key } e) return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var input = root.TryGetProperty("tool_input", out var i) && i.ValueKind == JsonValueKind.Object ? i : default;
        string? Text(string name) => input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool On(string name) => input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        var cwd = root.TryGetProperty("cwd", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;

        var (lines, reason) = tool switch
        {
            "Bash" when Text("command") is { } command => ([Code(command)],
                On("dangerouslyDisableSandbox") ? "It asks to leave the sandbox." : Risk.OfCommand(command)),
            "Edit" when Text("file_path") is { } path && Text("old_string") is { } old && Text("new_string") is { } now =>
                File(On("replace_all") ? "Edit everywhere in" : "Edit", path, Marked("- ", old) + "\n" + Marked("+ ", now), cwd, OfPath(path, cwd)),
            "Write" when Text("file_path") is { } path && Text("content") is { } content =>
                File("Write", path, content, cwd, OfPath(path, cwd) ?? (System.IO.File.Exists(path) ? Overwrites : null)),
            "Read" when Text("file_path") is { } path => File("Read", path, null, cwd, OfPath(path, cwd)),
            "WebFetch" when Text("url") is { } url => ([Say("Read this page:"), Code(url)], Risk.OfText(url)),
            "WebSearch" when Text("query") is { } query => ([Say("Search the web for:"), Code(query)], Risk.OfText(query)),
            _ => ((IReadOnlyList<BubbleLine>)[Say($"Tool: {tool}")], Unknown),
        };
        var agent = root.TryGetProperty("agent_id", out var a) && a.ValueKind == JsonValueKind.String;
        return new Approval(e.SessionId, e.Project, tool, key, lines, reason, agent);
    }

    private static BubbleLine Say(string text) => new(LineKind.Text, text);

    private static BubbleLine Code(string text)
    {
        var lines = text.Split('\n');
        var cut = string.Join('\n', lines.Take(Risk.MostLines));
        if (cut.Length > Risk.MostCharacters) cut = cut[..Risk.MostCharacters];
        return new(LineKind.Code, cut.Length < text.Length ? cut.TrimEnd() + "\n..." : text);
    }

    private static (IReadOnlyList<BubbleLine>, string?) File(string verb, string path, string? content, string? cwd, string? reason)
    {
        var name = cwd is not null && path.StartsWith(cwd.TrimEnd('/') + "/") ? path[(cwd.TrimEnd('/').Length + 1)..] : path;
        var title = Say($"{verb} `{name}`");
        reason ??= Risk.OfText(path) ?? (path.Contains('`') ? Risk.Unshowable : null) ?? (content is null ? null : Risk.OfText(content));
        return (string.IsNullOrEmpty(content) ? [title] : [title, Code(content)], reason);
    }

    private static string Marked(string mark, string text) => string.Join('\n', text.Split('\n').Select(l => mark + l));

    private static string? OfPath(string path, string? cwd)
    {
        if (cwd is null || !Path.IsPathRooted(path)) return Away;
        var inside = Path.GetRelativePath(cwd, Path.GetFullPath(path));
        if (Path.IsPathRooted(inside) || inside == ".." || inside.StartsWith("../")) return Away;
        return inside.Split('/').Any(p => p.StartsWith('.')) ? Settings : null;
    }
}

/// <summary>The open permission requests. Only <see cref="Give"/> can say yes, and only the buttons call it. Thread-safe.</summary>
public sealed class Approvals
{
    /// <summary>Long enough for a coffee, and shorter than the hook's own limit.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(580);
    /// <summary>A subagent's prompt does not appear in the terminal until MRUK lets go of it.</summary>
    public static readonly TimeSpan AgentPatience = TimeSpan.FromSeconds(30);

    private readonly List<(Approval Approval, TaskCompletionSource<Answer> Answer)> _open = [];
    private readonly Lock _gate = new();

    /// <summary>Waits for an answer. Without one, the terminal decides, as if MRUK were not there.</summary>
    public async Task<Answer> AskAsync(Approval approval, TimeSpan? patience = null)
    {
        var answer = new TaskCompletionSource<Answer>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) _open.Add((approval, answer));
        try { return await answer.Task.WaitAsync(patience ?? (approval.Agent ? AgentPatience : Patience)); }
        catch (TimeoutException) { return Answer.Terminal; }
        finally { Take(o => o.Id == approval.Id); }
    }

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<Approval> Open { get { lock (_gate) return [.. _open.Select(o => o.Approval)]; } }

    /// <returns>False when it was no longer open, or may not be allowed here.</returns>
    public bool Give(Guid id, Answer answer)
    {
        lock (_gate)
            if (answer == Answer.Allow && _open.Any(o => o.Approval.Id == id && o.Approval.Terminal is not null)) return false;
        var found = Take(o => o.Id == id);
        foreach (var (_, waiting) in found) waiting.TrySetResult(answer);
        return found.Count > 0;
    }

    /// <summary>Lets go of requests that were settled in the terminal.</summary>
    public void Apply(HookEvent e)
    {
        var settled = e.Name switch
        {
            // One result settles one request, even when the same command was asked for twice.
            "PostToolUse" or "PostToolUseFailure" => Take(o => o.SessionId == e.SessionId && o.Key == e.ToolKey, 1),
            // The main conversation can stop while a subagent is still asking.
            "Stop" or "StopFailure" or "UserPromptSubmit" => Take(o => o.SessionId == e.SessionId && !o.Agent),
            "Interrupt" or "SessionEnd" => Take(o => o.SessionId == e.SessionId),
            _ => [],
        };
        foreach (var (_, waiting) in settled) waiting.TrySetResult(Answer.Terminal);
    }

    private List<(Approval Approval, TaskCompletionSource<Answer> Answer)> Take(Func<Approval, bool> which, int most = int.MaxValue)
    {
        lock (_gate)
        {
            var found = _open.Where(o => which(o.Approval)).Take(most).ToList();
            foreach (var o in found) _open.Remove(o);
            return found;
        }
    }
}

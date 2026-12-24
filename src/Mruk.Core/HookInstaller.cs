using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mruk.Core;

/// <summary>Adds or removes MRUK's hooks and status line in Claude Code's settings.json and leaves everything else alone.</summary>
public static class HookInstaller
{
    public static readonly string[] Events =
    [
        "UserPromptSubmit", "PermissionRequest", "PostToolUse", "PostToolUseFailure",
        "Notification", "Stop", "StopFailure", "Interrupt", "SessionEnd",
    ];

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    // The hook's parent is Claude Code, which runs in the tab to go back to.
    private static readonly string Where = $" -H \"{HookServer.AppHeader}: $__CFBundleIdentifier\" -H \"{HookServer.ProgramHeader}: $TERM_PROGRAM\""
        + $" -H \"{HookServer.TtyHeader}: $(ps -o tty= -p $PPID 2>/dev/null | tr -d ' ')\"";

    /// <summary>
    /// Wave cannot be told from outside which tab to show, so its tab gets a badge to find it by. Wave takes the badge
    /// away once the tab is looked at. It runs in the session itself, so Wave's access token stays there.
    /// </summary>
    private static string? Badge(string name) => name switch
    {
        "PermissionRequest" => Badge("bell-exclamation", "#FFB627", 20),
        "StopFailure" => Badge("triangle-exclamation", "#F0524F", 15),
        "Stop" => Badge("check", "#91E196", 10),
        _ => null,
    };

    private static string Badge(string icon, string colour, int priority) =>
        $"[ -n \"$WAVETERM_BLOCKID\" ] && wsh badge {icon} --color '{colour}' --priority {priority} </dev/null >/dev/null 2>&1";

    /// <summary>Prints nothing and always succeeds, so Claude Code is unaffected when MRUK is not running.</summary>
    public static string Command(int port, string name = "") =>
        $"curl -s -m 1 -o /dev/null -H '{HookServer.Header}: 1'{Where} -H 'Expect:' --data-binary @- http://127.0.0.1:{port}/hook"
        + (Badge(name) is { } badge ? $" && {badge}" : "") + " || true";

    /// <summary>
    /// Waits for the buttons, and prints the decision for Claude Code. Without an answer, or without MRUK, it prints nothing,
    /// and Claude Code's own prompt decides.
    /// </summary>
    public static string AskCommand(int port) =>
        // The badge has to be there while the request waits, and only when MRUK is running.
        $"{{ curl -s -m 1 -o /dev/null http://127.0.0.1:{port}/ </dev/null && {Badge("PermissionRequest")}; }} >/dev/null 2>&1 & "
        + $"curl -sf --connect-timeout 1 -m 590 -H '{HookServer.Header}: 1'{Where}"
        + $" -H \"{HookServer.FromHeader}: $CLAUDE_CODE_ENTRYPOINT\" -H 'Expect:' --data-binary @- http://127.0.0.1:{port}/ask || true";

    // The user's own status line stays inside, on lines of its own, so that it can be found again.
    private const string LineStart = "\n{\n", LineEnd = "\n}";

    /// <summary>Sends a copy of the status line data to MRUK, then runs the user's own status line, if any, on the same data.</summary>
    public static string StatusCommand(int port, string? own) =>
        $"mruk=$(cat); printf %s \"$mruk\" | curl -s -m 1 -o /dev/null -H '{HookServer.Header}: 1' -H 'Expect:' --data-binary @- http://127.0.0.1:{port}/usage >/dev/null 2>&1 & "
        + (string.IsNullOrWhiteSpace(own) ? ":" : $"printf %s \"$mruk\" |{LineStart}{own}{LineEnd}");

    public static void Install(int port, string? path = null) => Edit(path, (root, hooks) =>
    {
        if (root["statusLine"] is null) root["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = StatusCommand(port, null) };
        else if (root["statusLine"] is JsonObject line && Command(line) is { } own) line["command"] = StatusCommand(port, own);

        foreach (var name in Events)
        {
            if (hooks[name] is not JsonArray groups) hooks[name] = groups = [];
            groups.Add((JsonNode)new JsonObject
            {
                ["hooks"] = new JsonArray(new JsonObject
                {
                    ["type"] = "command",
                    ["command"] = name == "PermissionRequest" ? AskCommand(port) : Command(port, name),
                    ["timeout"] = name == "PermissionRequest" ? 600 : 2,
                }),
            });
        }
    });

    public static void Uninstall(string? path = null) => Edit(path, (_, _) => { });

    private static void Edit(string? path, Action<JsonObject, JsonObject> add)
    {
        path ??= DefaultPath;
        // A file that is not valid JSON throws here, before anything is written.
        var root = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new JsonException("Expected a JSON object.") : [];

        if (root["hooks"] is not JsonObject hooks) root["hooks"] = hooks = [];
        RemoveOurs(hooks);
        RestoreStatusLine(root);
        add(root, hooks);
        if (hooks.Count == 0) root.Remove("hooks");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) File.Copy(path, $"{path}.mruk-backup", overwrite: true);
        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }) + "\n");
    }

    private static void RemoveOurs(JsonObject hooks)
    {
        foreach (var name in hooks.Select(p => p.Key).ToList())
        {
            if (hooks[name] is not JsonArray groups) continue;
            var removed = false;
            foreach (var group in groups.OfType<JsonObject>().ToList())
            {
                if (group["hooks"] is not JsonArray handlers) continue;
                foreach (var h in handlers.OfType<JsonObject>().Where(IsOurs).ToList())
                {
                    handlers.Remove(h);
                    removed = true;
                }
                if (removed && handlers.Count == 0) groups.Remove(group);
            }
            if (removed && groups.Count == 0) hooks.Remove(name);
        }
    }

    private static void RestoreStatusLine(JsonObject root)
    {
        if (root["statusLine"] is not JsonObject line || !IsOurs(line) || Command(line) is not { } command) return;
        var start = command.IndexOf(LineStart, StringComparison.Ordinal);
        if (start < 0 || !command.EndsWith(LineEnd)) root.Remove("statusLine");
        else line["command"] = command[(start + LineStart.Length)..^LineEnd.Length];
    }

    private static string? Command(JsonObject handler) => handler["command"] is JsonValue v && v.TryGetValue<string>(out var c) ? c : null;

    private static bool IsOurs(JsonObject handler) => Command(handler)?.Contains($"{HookServer.Header}: 1") == true;
}

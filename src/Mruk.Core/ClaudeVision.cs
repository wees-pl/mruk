using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mruk.Core;

/// <summary>
/// Asks Claude about a picture through the installed Claude Code and its login. That run can only look and answer:
/// it has no tools, MCP servers, hooks or skills, and its session is not saved.
/// </summary>
public sealed class ClaudeVision(string? path, string? model) : IVision
{
    public const string NotFound = "I cannot find Claude Code. Set \"ClaudePath\" in my settings to the result of: which claude";
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    public async Task<string> AskAsync(byte[] image, IReadOnlyList<Turn> earlier, string? question, CancellationToken cancel = default)
    {
        var claude = await FindAsync(path) ?? throw new VisionException(NotFound);

        var start = new ProcessStartInfo(claude, Arguments(model))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            // Away from any project, so no project settings are read.
            WorkingDirectory = Path.GetTempPath(),
        };
        // An app opened from Finder has a short PATH, and some installations need node.
        start.Environment["PATH"] = string.Join(':', Path.GetDirectoryName(claude), "/opt/homebrew/bin", "/usr/local/bin", start.Environment["PATH"]);
        // Set when MRUK was started from inside Claude Code.
        start.Environment.Remove("CLAUDECODE");

        using var process = Process.Start(start)!;
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timer.CancelAfter(Limit);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timer.Token);
            var errors = process.StandardError.ReadToEndAsync(timer.Token);
            try
            {
                await process.StandardInput.WriteLineAsync(Message(image, earlier, question).AsMemory(), timer.Token);
                process.StandardInput.Close();
            }
            catch (IOException) { /* It stopped early. The output says why. */ }
            await process.WaitForExitAsync(timer.Token);
            return Answer(await output, await errors);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new VisionException("Claude took too long. Try again.");
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }

    public static string[] Arguments(string? model) =>
    [
        "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
        "--tools", "", "--strict-mcp-config", "--disable-slash-commands", "--no-session-persistence",
        // Without this, MRUK would announce his own question.
        "--settings", """{"disableAllHooks":true}""",
        "--system-prompt", VisionPrompt.Instructions,
        .. string.IsNullOrWhiteSpace(model) ? Array.Empty<string>() : ["--model", model],
    ];

    private static string Message(byte[] image, IReadOnlyList<Turn> earlier, string? question) => new JsonObject
    {
        ["type"] = "user",
        ["message"] = new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(
                new JsonObject
                {
                    ["type"] = "image",
                    ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/png", ["data"] = Convert.ToBase64String(image) },
                },
                new JsonObject { ["type"] = "text", ["text"] = Text(earlier, question) }),
        },
    }.ToJsonString();

    // Every question is a new run, so the earlier ones are told again.
    private static string Text(IReadOnlyList<Turn> earlier, string? question)
    {
        if (earlier.Count == 0) return VisionPrompt.Question(question);
        var told = string.Join("\n\n", earlier.Select(t => $"User: {t.Question}\nYou: {t.Answer}"));
        return $"Our conversation about this picture so far:\n\n{told}\n\nThe user's new question:\n{VisionPrompt.Question(question)}";
    }

    private static string Answer(string output, string errors)
    {
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            JsonObject? item;
            try { item = JsonNode.Parse(line) as JsonObject; }
            catch (JsonException) { continue; }
            if ((string?)item?["type"] != "result") continue;

            var text = ((string?)item["result"])?.Trim();
            var failed = (bool?)item["is_error"] == true;
            if (failed && text is not null && (text.Contains("/login") || text.Contains("signed in")))
                throw new VisionException("Claude Code is not signed in. Run claude in a terminal, use /login, then ask me again.");
            if (failed || string.IsNullOrEmpty(text)) throw new VisionException($"Claude could not answer. {Short(text)}".Trim());
            return text;
        }
        throw new VisionException($"Claude Code stopped without an answer. {Short(errors)}".Trim());
    }

    private static string? Short(string? text) => text?.Trim() is { Length: > 160 } t ? t[..157] + "..." : text?.Trim();

    public static async Task<string?> FindAsync(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return File.Exists(configured) ? configured : null;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] usual = [$"{home}/.local/bin/claude", $"{home}/.claude/local/claude", "/opt/homebrew/bin/claude", "/usr/local/bin/claude", $"{home}/.bun/bin/claude"];
        return usual.FirstOrDefault(File.Exists) ?? FindInNvm(home) ?? await AskShellsAsync();
    }

    /// <summary>The copy under the newest Node version that has one.</summary>
    public static string? FindInNvm(string home)
    {
        var versions = Path.Combine(home, ".nvm", "versions", "node");
        if (!Directory.Exists(versions)) return null;
        return Directory.GetDirectories(versions)
            .OrderByDescending(d => Version.TryParse(Path.GetFileName(d).TrimStart('v'), out var v) ? v : new Version(0, 0))
            .Select(d => Path.Combine(d, "bin", "claude"))
            .FirstOrDefault(File.Exists);
    }

    // For installations that only a shell's own setup knows about. The user's shell comes first.
    private static async Task<string?> AskShellsAsync()
    {
        foreach (var shell in new[] { Environment.GetEnvironmentVariable("SHELL"), "/bin/zsh", "/bin/bash" }.Distinct())
            if (Path.GetFileName(shell) is "zsh" or "bash" && File.Exists(shell) && await AskShellAsync(shell) is { } found)
                return found;
        return null;
    }

    private static async Task<string?> AskShellAsync(string shell)
    {
        using var process = Process.Start(new ProcessStartInfo(shell, ["-lic", "command -v claude"])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        process.StandardInput.Close();
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            _ = process.StandardError.ReadToEndAsync(timer.Token);
            var lines = await process.StandardOutput.ReadToEndAsync(timer.Token);
            return lines.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith('/') && File.Exists(l));
        }
        catch (OperationCanceledException) { return null; }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }

    public void Dispose() { }
}

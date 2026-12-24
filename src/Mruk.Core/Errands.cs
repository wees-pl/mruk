using System.Diagnostics;

namespace Mruk.Core;

/// <summary>A task that the user typed, running as an ordinary Claude Code session in a terminal window.</summary>
public sealed record Errand(string SessionId, string Folder, DateTimeOffset Started)
{
    public string Project => HookEvent.ProjectName(Folder);
}

/// <summary>
/// Starts Claude Code for the user, one task at a time. Only the menu calls this. Nothing that arrives at the local
/// server can: it must stay that way, or another program could start work here.
/// </summary>
public sealed class Errands(string? directory = null, TimeProvider? clock = null)
{
    /// <summary>How long a terminal window may take to appear.</summary>
    public static readonly TimeSpan Opening = TimeSpan.FromMinutes(1);
    /// <summary>After this much silence something is probably in the way.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(25);

    private readonly string _directory = directory ?? Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "tasks");
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private bool _heard, _wondered;

    public Errand? Last { get; private set; }

    // ---- Folders

    /// <summary>Why Claude may not be started in this folder, or null when it may.</summary>
    public static string? Refusal(string folder, string? home = null)
    {
        home = Real(home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (!Path.IsPathRooted(folder) || !Directory.Exists(folder)) return "I cannot find that folder.";
        folder = Real(folder);
        if (Inside(home, folder)) return "That is your whole home folder, or more. Pick one project.";
        if (Inside(folder, home) && Path.GetRelativePath(home, folder).Split('/') is var parts && (parts[0] == "Library" || parts.Any(p => p.StartsWith('.'))))
            return "Settings and keys live there. Pick a project.";
        return null;
    }

    /// <summary>Whether git could bring back what a task changes.</summary>
    public static bool HasGit(string folder)
    {
        for (var at = new DirectoryInfo(folder); at is not null; at = at.Parent)
            if (Path.Exists(Path.Combine(at.FullName, ".git"))) return true;
        return false;
    }

    /// <summary>What the question window says before anything starts.</summary>
    public static string Note(string folder, string? home = null)
    {
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var shown = Inside(folder, home) ? "~/" + Path.GetRelativePath(home, folder) : folder;
        return $"Claude Code starts in {shown}, in a Terminal window. It counts towards your Claude usage."
            + (HasGit(folder) ? "" : " There is no git here, so its edits cannot be undone.");
    }

    // The Mac's disk ignores case.
    private static bool Inside(string path, string parent) =>
        (path.TrimEnd('/') + "/").StartsWith(parent.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    // Links in the middle of a path count too.
    private static string Real(string path)
    {
        var real = "/";
        foreach (var part in Path.GetFullPath(path).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            real = Path.Combine(real, part);
            if (new DirectoryInfo(real).ResolveLinkTarget(returnFinalTarget: true) is { } target) real = target.FullName;
        }
        return real;
    }

    // ---- Starting

    /// <summary>Writes the script that a terminal window will run, and remembers the task.</summary>
    public string Prepare(string claude, string folder, string request)
    {
        var errand = new Errand(Guid.NewGuid().ToString(), folder, _clock.GetUtcNow());
        // Readable by the user only: the request is in there until the window has opened.
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        Directory.CreateDirectory(_directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(_directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var script = Path.Combine(_directory, errand.SessionId + ".command");
        File.WriteAllText(script, Script(claude, errand, request, PidFile(errand)));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        (Last, _heard, _wondered) = (errand, false, false);
        return script;
    }

    /// <summary>
    /// The permission mode is always named, so that settings which skip questions do not apply here. The script deletes
    /// itself, and Claude Code takes over its process number.
    /// </summary>
    public static string Script(string claude, Errand errand, string request, string pidFile) => $"""
        #!/bin/sh
        rm -f -- "$0"
        cd -- {Quote(errand.Folder)} || exit 1
        echo $$ > {Quote(pidFile)}
        unset CLAUDECODE
        PATH={Quote(Path.GetDirectoryName(claude)!)}:"$PATH"; export PATH
        exec {Quote(claude)} --permission-mode default --session-id {errand.SessionId} -- {Quote(request.Trim())}

        """;

    /// <summary>One word for the shell, whatever is in it.</summary>
    public static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";

    /// <summary>The window did not open.</summary>
    public void Forget() => Last = null;

    private string PidFile(Errand errand) => Path.Combine(_directory, errand.SessionId + ".pid");

    // ---- Following it

    public bool IsLast(string sessionId) => Last?.SessionId == sessionId;

    public void Apply(HookEvent e) => _heard |= IsLast(e.SessionId);

    /// <summary>True while the last task still has something to do. A finished one may stay open in its window.</summary>
    public bool IsBusy(IReadOnlyList<SessionView> sessions)
    {
        if (Last is not { } last) return false;
        if (Alive(last) is not { } alive) return _clock.GetUtcNow() - last.Started < Opening;
        if (!alive) return false;
        return sessions.FirstOrDefault(s => s.Id == last.SessionId) is { } seen ? seen.Mood is Mood.Working or Mood.Waiting : !_heard;
    }

    /// <summary>True once, when a task was started and nothing has been heard of it.</summary>
    public bool IsOddlyQuiet()
    {
        if (_wondered || _heard || Last is not { } last || _clock.GetUtcNow() - last.Started < Quiet) return false;
        return _wondered = true;
    }

    /// <returns>Null when the window has not opened yet.</returns>
    private bool? Alive(Errand errand)
    {
        try
        {
            if (!int.TryParse(File.ReadAllText(PidFile(errand)), out var pid)) return null;
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (IOException) { return null; }
    }
}

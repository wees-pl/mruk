using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mruk.Core;

/// <summary>
/// Decides which commands may be allowed from the bubble. It looks for reasons to refuse, and being wrong in that
/// direction only costs a trip to the terminal. It is a safety net for quick clicks, not a sandbox.
/// </summary>
public static partial class Risk
{
    public const string Lasting = "It can delete or change things for good.", Outside = "It reaches other computers.",
        Hidden = "It runs something I cannot see.", Unshowable = "It has characters I cannot show.", Long = "It is too long to show in full.";
    public const int MostCharacters = 500, MostLines = 12;

    private static readonly HashSet<string> LastingWords =
    [
        "rm", "rmdir", "unlink", "shred", "srm", "trash", "dd", "truncate", "mv", "cp", "tee", "ln", "rsync", "diskutil", "hdiutil", "newfs", "fdisk",
        "sudo", "su", "doas", "chmod", "chown", "chgrp", "chflags", "xattr", "kill", "killall", "pkill", "shutdown", "reboot", "halt",
        "launchctl", "systemctl", "crontab", "defaults", "security", "csrutil", "spctl", "tccutil", "dscl", "passwd", "networksetup", "scutil", "pmset", "nvram",
        "docker", "podman", "kubectl", "helm", "terraform", "tofu", "pulumi", "ansible", "ansible-playbook", "vagrant",
        "psql", "mysql", "mariadb", "sqlite3", "sqlcmd", "mongosh", "mongo", "redis-cli",
        "delete", "destroy", "drop", "purge", "prune", "remove", "uninstall", "reset", "wipe", "erase", "cleanup",
        "-delete", "-exec", "-execdir", "-ok", "-okdir", "-fprint", "-fprintf", "-fls", "--delete", "--force", "--hard", "--in-place", "--no-verify", "--yes", "--write",
    ];

    private static readonly HashSet<string> OutsideWords =
    [
        "curl", "wget", "http", "https", "xh", "aria2c", "ssh", "scp", "sftp", "ftp", "telnet", "nc", "ncat", "netcat", "socat", "mail", "sendmail",
        "aws", "az", "gcloud", "gsutil", "azd", "doctl", "heroku", "fly", "flyctl", "vercel", "netlify", "wrangler", "firebase", "supabase",
        "publish", "unpublish", "deploy", "release", "push", "upload", "login", "logout",
    ];

    private static readonly HashSet<string> HiddenWords =
    [
        "eval", "sh", "bash", "zsh", "dash", "ksh", "fish", "csh", "tcsh", "pwsh", "powershell", "osascript", "xargs",
        "perl", "ruby", "php", "lua", "tclsh", "awk", "gawk", "mawk",
    ];

    // Ordinary words as well, so these count only where a program can start.
    private static readonly HashSet<string> LastingPrograms = ["install", "at", "service", "tar", "unzip", "patch"];
    private static readonly HashSet<string> HiddenPrograms =
    [
        ".", "source", "exec", "cmd", "expect", "parallel", "alias", "unalias", "function", "trap", "enable", "builtin", "command", "coproc",
        "watch", "script", "open", "vim", "vi", "nvim", "emacs", "ed", "ex", "npx", "bunx", "uvx", "pipx",
    ];
    private static readonly HashSet<string> Wrappers = ["env", "time", "nohup", "nice", "timeout", "gtimeout", "caffeinate", "arch", "stdbuf", "if", "then", "else", "elif", "do", "while", "until", "!"];

    private static readonly HashSet<string> SafeGit =
        ["status", "log", "diff", "show", "add", "commit", "blame", "rev-parse", "ls-files", "ls-tree", "describe", "shortlog", "grep", "merge-base", "cat-file", "version", "help"];
    private static readonly HashSet<string> SafeGh = ["view", "list", "status", "diff", "checks"];

    // Harmless redirections: 2>&1, >&2, >/dev/null.
    [GeneratedRegex(@"(\d?>&\d|(\d|&)?>>?\s*/dev/null)(?=[\s;&|)]|$)")] private static partial Regex Quiet();
    [GeneratedRegex(@"[;&|\n(){}]+")] private static partial Regex Steps();
    [GeneratedRegex(@"[\s,=:]+")] private static partial Regex Gaps();
    [GeneratedRegex(@"^\w+\+?=")] private static partial Regex Assignment();

    /// <summary>Null when the command may be allowed from the bubble. Otherwise the reason, as a sentence.</summary>
    public static string? OfCommand(string command)
    {
        if (OfText(command) is { } unreadable) return unreadable;
        // Anything the shell would replace before running is not what the bubble shows.
        if (command.Contains('`') || command.Contains("$(") || command.Contains("$'") || command.Contains("$\"")
            || command.Contains("<(") || command.Contains(">(") || command.Contains("${")) return Hidden;

        // Joined the way the shell joins them, so that r\m and "r"m are still rm. The Mac's disk ignores case.
        var plain = Quiet().Replace(command.Replace("\\\n", " "), " ").Replace("\\", "").Replace("\"", "").Replace("'", "").ToLowerInvariant();
        if (plain.Contains('>')) return Lasting;

        var assigns = false;
        foreach (var step in Steps().Split(plain))
        {
            foreach (var word in Gaps().Split(step).Where(w => w.Length > 0))
                if ((OfWord(word) ?? OfWord(Program(word))) is { } found) return found;

            var words = step.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
            while (words.Count > 0 && Assignment().IsMatch(words[0]))
            {
                // PATH=... and the like change which program runs.
                if (words[0].Split('=')[0] is var name && (name.EndsWith("path") || name.StartsWith("ld_") || name.StartsWith("dyld_") || name.StartsWith("git_")
                    || name is "ifs" or "env" or "bash_env" or "editor" or "pager" or "node_options" or "pythonstartup")) return Hidden;
                assigns = true;
                words.RemoveAt(0);
            }
            // These only start what follows them.
            while (words.Count > 0 && Wrappers.Contains(Program(words[0])))
                do words.RemoveAt(0); while (words.Count > 0 && (words[0].StartsWith('-') || char.IsDigit(words[0][0]) || Assignment().IsMatch(words[0])));
            // A name put together from pieces.
            if (assigns && plain.Contains('$')) return Hidden;
            if (words.Count == 0) continue;
            // A program whose name is only known when it runs.
            if (words[0].IndexOfAny(['$', '*', '?', '[', '!', '~']) >= 0) return Hidden;

            if (LastingPrograms.Contains(Program(words[0]))) return Lasting;
            if (HiddenPrograms.Contains(Program(words[0]))) return Hidden;
            if (OfProgram(Program(words[0]), words) is { } reason) return reason;
            for (var i = 1; i < words.Count; i++)
                if (Program(words[i]) is "git" or "gh" or "python" or "python3" or "node" or "sed" or "npm" && OfProgram(Program(words[i]), words[i..]) is { } inner) return inner;
        }
        return null;
    }

    /// <summary>Whether a text can be shown exactly as it is.</summary>
    public static string? OfText(string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (rune.Value is not ('\n' or '\t') && (rune == Rune.ReplacementChar || Rune.GetUnicodeCategory(rune)
                is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                || (rune != new Rune(' ') && Rune.GetUnicodeCategory(rune) == UnicodeCategory.SpaceSeparator))) return Unshowable;
        return text.Length > MostCharacters || text.Count(c => c == '\n') >= MostLines ? Long : null;
    }

    private static string Program(string word) => word[(word.LastIndexOf('/') + 1)..];

    private static string? OfWord(string word) =>
        LastingWords.Contains(word) || word.StartsWith("mkfs") || word.StartsWith("--force") ? Lasting
        : OutsideWords.Contains(word) ? Outside
        : HiddenWords.Contains(word) ? Hidden : null;

    private static string? OfProgram(string program, List<string> words)
    {
        var rest = words.Skip(1).ToList();
        switch (program)
        {
            case "git":
                var action = rest.FirstOrDefault(w => !w.StartsWith('-'));
                if (action is null) return rest.Count == 0 || rest[0] is "--version" or "--help" ? null : Hidden;
                // An option in front can change what git runs, or where.
                if (rest[0] != action && rest[0] != "--no-pager") return Hidden;
                if (action is "push" or "fetch" or "pull" or "clone" or "remote" or "send-email" or "ls-remote") return Outside;
                if (!SafeGit.Contains(action)) return Lasting;
                if (rest.Any(w => w.StartsWith("--output") || w.StartsWith("--open") || w.StartsWith("-o") || w.StartsWith("--ext-diff") || w.StartsWith("--textconv"))) return Hidden;
                return action == "commit" && rest.Any(w => w.StartsWith("--am") || Regex.IsMatch(w, "^-[a-z]*n") || w.StartsWith("--no-v") || w.StartsWith("--fixup")) ? Lasting : null;
            case "gh":
                var asked = rest.Where(w => !w.StartsWith('-')).Take(2).ToList();
                return asked.Count == 2 && SafeGh.Contains(asked[1]) && asked[0] != "extension" ? null : Outside;
            case "python" or "python3" or "node" or "deno":
                // With nothing to run it reads its program from somewhere else.
                return rest.Count == 0 || rest.Any(w => w == "-" || w.StartsWith("-c") || w.StartsWith("-e") || w.StartsWith("-p") || w is "eval" or "--eval" or "--print") ? Hidden : null;
            case "sed":
                return rest.Any(w => w.StartsWith("-i")) ? Lasting : rest.Any(w => w.StartsWith("-f")) ? Hidden : null;
            case "npm" or "pnpm" or "yarn" or "bun" or "pip" or "pip3" or "brew" or "gem" or "cargo" or "uv" or "poetry":
                if (rest.FirstOrDefault(w => !w.StartsWith('-')) is "install" or "i" or "ci" or "add" or "update" or "upgrade" or "exec" or "x" or "dlx") return Outside;
                return program == "bun" ? OfProgram("deno", words) : null;
            case "sort":
                return rest.Any(w => w.StartsWith("-o") || w.StartsWith("--output")) ? Lasting : null;
            case "fd":
                return rest.Any(w => w is "-x" or "--exec" or "--exec-batch") ? Hidden : null;
            default:
                return null;
        }
    }
}

using System.Text.RegularExpressions;

namespace Mruk.Core;

/// <summary>Where a session can be seen: the app, and in macOS Terminal also the tab.</summary>
/// <param name="App">The app's bundle identifier.</param>
/// <param name="Tty">The terminal device, such as ttys003. Every tab has its own.</param>
public sealed partial record Spot(string? App, string? Tty)
{
    public const string Terminal = "com.apple.Terminal", Wave = "dev.commandline.waveterm";

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.-]+$")] private static partial Regex BundleId();
    [GeneratedRegex(@"^ttys\d+$")] private static partial Regex Device();

    /// <summary>Reads what the hooks send. Everything that does not look right is dropped.</summary>
    /// <param name="program">$TERM_PROGRAM. It wins, because the bundle identifier is inherited from whatever opened the terminal.</param>
    /// <returns>Null when there is nowhere to go.</returns>
    public static Spot? Read(string? bundle, string? program, string? tty)
    {
        var app = program switch { "Apple_Terminal" => Terminal, "waveterm" => Wave, _ => bundle };
        if (app is null || !BundleId().IsMatch(app)) return null;
        return new Spot(app, app == Terminal && tty is not null && Device().IsMatch(tty) ? tty : null);
    }

    /// <summary>Selects the tab with the device given as an argument, and brings its window to the front.</summary>
    /// <remarks>Windows are found by id, because their order changes on the way. A window without tabs is skipped.</remarks>
    public const string SelectTab = """
        on run argv
          set wanted to "/dev/" & item 1 of argv
          if application "Terminal" is not running then return "no"
          tell application "Terminal"
            repeat with i in (get id of every window)
              set n to contents of i
              try
                repeat with t in (get tabs of window id n)
                  if tty of t is wanted then
                    set miniaturized of window id n to false
                    set selected of t to true
                    set index of window id n to 1
                    activate
                    return "yes"
                  end if
                end repeat
              end try
            end repeat
          end tell
          return "no"
        end run
        """;
}

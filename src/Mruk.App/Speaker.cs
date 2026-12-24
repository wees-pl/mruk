using System.ComponentModel;
using System.Diagnostics;
using Mruk.Core;

namespace Mruk.App;

/// <summary>Plays sounds with the player that comes with macOS. Silent on other systems.</summary>
internal static class Speaker
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), $"mruk-sounds-{Environment.ProcessId}");
    private static readonly Lock Writing = new();
    private static readonly Lock Talking = new();
    private static Process? _talk;
    private static int _talks;

    /// <summary>Returns at once. A sound that cannot be played is not worth a message.</summary>
    public static void Play(Sound sound, Skin skin)
    {
        if (!OperatingSystem.IsMacOS()) return;
        _ = Task.Run(() =>
        {
            try { using var player = Process.Start("/usr/bin/afplay", [FileFor(sound, skin)]); }
            catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException) { }
        });
    }

    /// <summary>He talks until he is finished or hushed. Only one thing at a time.</summary>
    /// <param name="started">Gets his movement when he begins, on another thread.</param>
    public static void Talk(Speech speech, Skin skin, int phrase, Action<double[]> started)
    {
        Hush();
        if (!OperatingSystem.IsMacOS()) return;
        var number = Volatile.Read(ref _talks);
        _ = Task.Run(() =>
        {
            try
            {
                var samples = Babble.Samples(speech, skin, phrase);
                var path = FileFor($"{skin}-babble-{speech}-{phrase}".ToLowerInvariant(), () => Sounds.Wav(samples));
                lock (Talking)
                {
                    // Hushed before he could begin.
                    if (number != _talks) return;
                    _talk = Process.Start("/usr/bin/afplay", [path]);
                }
                started(Babble.Movement(samples));
            }
            catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException) { }
        });
    }

    public static void Hush()
    {
        lock (Talking)
        {
            _talks++;
            if (_talk is not { } talk) return;
            _talk = null;
            // Kill does nothing when he has already finished.
            try { talk.Kill(); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
            talk.Dispose();
        }
    }

    private static string FileFor(Sound sound, Skin skin) => FileFor(Sounds.Name(sound, skin), () => Sounds.Wav(sound, skin));

    /// <summary>Written once, the first time it is needed.</summary>
    private static string FileFor(string name, Func<byte[]> sound)
    {
        var path = Path.Combine(Folder, name + ".wav");
        lock (Writing)
        {
            if (File.Exists(path)) return path;
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(path, sound());
        }
        return path;
    }

    public static void CleanUp()
    {
        Hush();
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

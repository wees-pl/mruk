using System.Diagnostics;

namespace Mruk.Core;

/// <summary>Takes one picture with macOS's own tool. The file exists only until it has been read.</summary>
public static class Screenshot
{
    private const int LongestSide = 1800;

    public static string[] WindowArguments(long id, string path) => ["-x", "-o", "-l", id.ToString(), path];

    public static string[] ScreenArguments(Box screen, string path) =>
        ["-x", "-R", FormattableString.Invariant($"{screen.X:0},{screen.Y:0},{screen.W:0},{screen.H:0}"), path];

    /// <summary>macOS shows its crosshair. Escape cancels.</summary>
    public static string[] SelectionArguments(string path) => ["-x", "-i", "-s", path];

    public static async Task<byte[]> OfWindowAsync(long id) => await TakeAsync(path => WindowArguments(id, path)) ?? throw Missing();

    public static async Task<byte[]> OfScreenAsync(Box screen) => await TakeAsync(path => ScreenArguments(screen, path)) ?? throw Missing();

    /// <summary>Null when the user cancelled.</summary>
    public static Task<byte[]?> OfSelectionAsync() => TakeAsync(SelectionArguments);

    private static VisionException Missing() => new("I could not take the picture. The window may be gone.");

    private static async Task<byte[]?> TakeAsync(Func<string, string[]> arguments)
    {
        // Created by the runtime with access for this user only.
        var folder = Directory.CreateTempSubdirectory("mruk-").FullName;
        try
        {
            var path = Path.Combine(folder, "shot.png");
            await RunAsync("/usr/sbin/screencapture", arguments(path));
            if (!File.Exists(path)) return null;
            // Smaller pictures are answered much faster.
            if (await LongestSideAsync(path) > LongestSide)
                await RunAsync("/usr/bin/sips", ["-Z", LongestSide.ToString(), path]);
            return await File.ReadAllBytesAsync(path);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Reads width and height from the PNG header.</summary>
    public static async Task<int> LongestSideAsync(string path)
    {
        var header = new byte[24];
        await using var file = File.OpenRead(path);
        await file.ReadExactlyAsync(header);
        int At(int i) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(i));
        return Math.Max(At(16), At(20));
    }

    private static async Task RunAsync(string tool, string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync(), process.WaitForExitAsync());
    }
}

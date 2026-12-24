using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Mruk.Core;

namespace Mruk.App;

/// <summary>
/// Reads the pointer position and window bounds from macOS. Both use points with a top-left origin,
/// like Avalonia's window positions. Returns nothing on other systems.
/// </summary>
internal static class MacDesktop
{
    private const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint OnScreenOnly = 1, ExcludeDesktop = 16, Utf8 = 0x08000100;
    private const nint Int32Type = 3;
    private const int Session = 0;
    private const uint LeftButton = 0, LeftMouseDown = 1;

    [StructLayout(LayoutKind.Sequential)] private struct CGPoint { public double X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct CGRect { public double X, Y, W, H; }

    [DllImport(CG)] private static extern nint CGEventCreate(nint source);
    [DllImport(CG)] private static extern CGPoint CGEventGetLocation(nint e);
    [DllImport(CG)] private static extern byte CGEventSourceButtonState(int state, uint button);
    [DllImport(CG)] private static extern uint CGEventSourceCounterForEventType(int state, uint type);
    [DllImport(CG)] private static extern nint CGWindowListCopyWindowInfo(uint option, uint relativeTo);
    [DllImport(CG)] private static extern byte CGRectMakeWithDictionaryRepresentation(nint dictionary, out CGRect rect);
    [DllImport(CG)] private static extern byte CGPreflightScreenCaptureAccess();
    [DllImport(CG)] private static extern byte CGRequestScreenCaptureAccess();
    [DllImport(CF)] private static extern nint CFArrayGetCount(nint array);
    [DllImport(CF)] private static extern nint CFArrayGetValueAtIndex(nint array, nint index);
    [DllImport(CF)] private static extern nint CFDictionaryGetValue(nint dictionary, nint key);
    [DllImport(CF)] private static extern byte CFNumberGetValue(nint number, nint type, out int value);
    [DllImport(CF)] private static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);
    [DllImport(CF)] private static extern void CFRelease(nint reference);

    private static readonly bool Mac = OperatingSystem.IsMacOS();
    private static readonly nint Number = Key("kCGWindowNumber"), Owner = Key("kCGWindowOwnerPID"),
        Layer = Key("kCGWindowLayer"), Bounds = Key("kCGWindowBounds");

    private static nint Key(string name) => Mac ? CFStringCreateWithCString(0, name, Utf8) : 0;

    public static (double X, double Y)? Pointer()
    {
        if (!Mac) return null;
        var e = CGEventCreate(0);
        if (e == 0) return null;
        var p = CGEventGetLocation(e);
        CFRelease(e);
        return (p.X, p.Y);
    }

    /// <summary>By where the pointer is now. A window that moves or closes under the pointer is not always told that it has left.</summary>
    public static bool IsPointerOver(Window window)
    {
        if (!window.IsVisible) return false;
        if (Pointer() is not { } pointer) return window.IsPointerOver;
        var (size, scale) = (window.Bounds.Size, window.DesktopScaling);
        return new Box(window.Position.X, window.Position.Y, size.Width * scale, size.Height * scale).Contains(pointer.X, pointer.Y);
    }

    /// <summary>The left button: whether it is down, and how often it has gone down since login, in any app.</summary>
    public static (bool Down, long Presses)? Button() => Mac
        ? (CGEventSourceButtonState(Session, LeftButton) != 0, CGEventSourceCounterForEventType(Session, LeftMouseDown))
        : null;

    /// <summary>True when allowed. Otherwise macOS shows its own request.</summary>
    public static bool MayCaptureScreen() =>
        Mac && (CGPreflightScreenCaptureAccess() != 0 || CGRequestScreenCaptureAccess() != 0);

    public enum Shown { Nothing, App, Tab, NotAllowed }

    /// <summary>Brings a session to the front: its tab in macOS Terminal, and the app everywhere else.</summary>
    public static async Task<Shown> ShowAsync(Spot? spot)
    {
        if (!Mac || spot?.App is null) return Shown.Nothing;
        var refused = false;
        if (spot.Tty is not null)
        {
            // The first time, macOS asks whether MRUK may control Terminal, and this waits for the answer.
            var (exit, output, error) = await RunAsync("/usr/bin/osascript", "-e", Spot.SelectTab, spot.Tty);
            if (exit == 0 && output.Trim() == "yes") return Shown.Tab;
            refused = error.Contains("-1743");
        }
        if ((await RunAsync("/usr/bin/open", "-b", spot.App)).Exit != 0) return Shown.Nothing;
        return refused ? Shown.NotAllowed : Shown.App;
    }

    /// <summary>Runs a script in a new window of macOS Terminal. This needs no permission.</summary>
    public static async Task<bool> OpenInTerminalAsync(string script) =>
        Mac && (await RunAsync("/usr/bin/open", "-b", Spot.Terminal, script)).Exit == 0;

    private static async Task<(int Exit, string Output, string Error)> RunAsync(string tool, params string[] arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var (output, error) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            return (process.ExitCode, await output, await error);
        }
        catch (Win32Exception e) { return (-1, "", e.Message); }
    }

    /// <summary>Ordinary windows of other apps, front to back.</summary>
    public static IReadOnlyList<DesktopWindow> Windows()
    {
        if (!Mac) return [];
        var array = CGWindowListCopyWindowInfo(OnScreenOnly | ExcludeDesktop, 0);
        if (array == 0) return [];
        try
        {
            var result = new List<DesktopWindow>();
            for (nint i = 0; i < CFArrayGetCount(array); i++)
            {
                var info = CFArrayGetValueAtIndex(array, i);
                if (Int(info, Layer) != 0 || Int(info, Owner) == Environment.ProcessId || Int(info, Number) is not { } id) continue;
                var bounds = CFDictionaryGetValue(info, Bounds);
                if (bounds == 0 || CGRectMakeWithDictionaryRepresentation(bounds, out var r) == 0) continue;
                if (r.W < 120 || r.H < 80) continue;
                result.Add(new DesktopWindow(id, new Box(r.X, r.Y, r.W, r.H)));
            }
            return result;
        }
        finally
        {
            CFRelease(array);
        }
    }

    private static int? Int(nint dictionary, nint key)
    {
        var number = CFDictionaryGetValue(dictionary, key);
        return number != 0 && CFNumberGetValue(number, Int32Type, out var value) != 0 ? value : null;
    }
}

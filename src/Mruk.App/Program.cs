using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Mruk.Core;

namespace Mruk.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        switch (args)
        {
            case ["--install-hooks"]:
                HookInstaller.Install(Settings.Load().Port);
                Console.WriteLine($"Hooks added to {HookInstaller.DefaultPath}");
                return 0;
            case ["--uninstall-hooks"]:
                HookInstaller.Uninstall();
                Console.WriteLine($"Hooks removed from {HookInstaller.DefaultPath}");
                return 0;
        }

        return AppBuilder.Configure<MrukApplication>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = false })
            .StartWithClassicDesktopLifetime(args);
    }
}

internal sealed class MrukApplication : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Glass.ApplyToMenus(Resources);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The speech bubble is a second window and must not keep the app alive.
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = new RobotWindow(Settings.Load(), () => desktop.Shutdown());
        }
        base.OnFrameworkInitializationCompleted();
    }
}

using System.Diagnostics;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Meerkat.Platform.Linux;
using Meerkat.Platform.MacOS;
using Meerkat.Platform.Remote;
using Meerkat.Platform.Windows;
using Meerkat.Ssh;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // For password sign-in, ssh starts this executable a second time to fetch the password. That instance
        // must answer and exit before anything else happens: no window, no tray icon, no single-instance check.
        if (OpenSshClient.TryAnswerPasswordPrompt())
        {
            return 0;
        }

        // The one place that knows the operating system: it chooses what answers the interfaces of Meerkat.Platform.
        Action<IServiceCollection> addPlatform;
        string controlSocket;
        if (OperatingSystem.IsWindows())
        {
            // Where the program folder belongs to administrators, an update starts this executable once more with
            // their rights, only to put the new version in place. That instance, too, does its job and exits.
            if (WindowsPlatform.TryRunAsHelper(args) is { } helperExitCode)
            {
                return helperExitCode;
            }

            addPlatform = AddWindows;
            controlSocket = new WindowsAppPaths().ControlSocket;
        }
        else if (OperatingSystem.IsLinux())
        {
            addPlatform = AddLinux;
            controlSocket = new LinuxAppPaths().ControlSocket;
        }
        else if (OperatingSystem.IsMacOS())
        {
            // Started from the Finder or at sign-in, the program would not find what a terminal finds.
            MacPlatform.CompleteSearchPath();
            addPlatform = AddMacOS;
            controlSocket = new MacAppPaths().ControlSocket;
        }
        else
        {
            Console.Error.WriteLine("Meerkat does not run on this system.");
            return 1;
        }

        // One Meerkat runs for a user. A second start hands its command to the first, and ends.
        LaunchDecision launch;
        try
        {
            launch = AppLaunch.Start(args, controlSocket, Console.Out);
        }
        catch (IOException exception)
        {
            // Without its place Meerkat could run twice, so it does not run; but it says why.
            return Run(() => new App(exception.Message), args);
        }

        if (launch.Instance is null)
        {
            return launch.ExitCode;
        }

        int exitCode;
        bool restart;
        using (launch.Instance)
        {
            App? app = null;
            exitCode = Run(() => app = new App(addPlatform, launch.Instance, launch.Command), args);
            restart = app?.RestartRequested == true;
        }

        // Only after the place is free can the next instance start without mistaking itself for a duplicate.
        if (restart && Environment.ProcessPath is { } executable)
        {
            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = false });
        }

        return exitCode;
    }

    private static int Run(Func<App> create, string[] args)
    {
        var builder = AppBuilder.Configure(create).UsePlatformDetect().LogToTrace();
        if (OperatingSystem.IsLinux())
        {
            // On X11 the class of the windows names the desktop entry, so the desktop knows whose they are.
            builder = builder.With(new X11PlatformOptions { WmClass = LinuxApplication.Id });
        }
        else if (OperatingSystem.IsMacOS())
        {
            // Meerkat lives in the menu bar and on the screen, not in the Dock or the app switcher.
            builder = builder.With(new MacOSPlatformOptions { ShowInDock = false });
        }

        return builder.StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindows(IServiceCollection services) => services.AddWindowsPlatform();

    [SupportedOSPlatform("linux")]
    private static void AddLinux(IServiceCollection services) => services.AddLinuxPlatform();

    [SupportedOSPlatform("macos")]
    private static void AddMacOS(IServiceCollection services) => services.AddMacPlatform();
}

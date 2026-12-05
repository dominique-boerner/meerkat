using System.Diagnostics;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Meerkat.Platform.Windows;
using Meerkat.Ssh;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.App;

public static class Program
{
    private const string SingleInstanceMutexName = "Meerkat.SingleInstance";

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
        if (OperatingSystem.IsWindows())
        {
            // Where the program folder belongs to administrators, an update starts this executable once more with
            // their rights, only to put the new version in place. That instance, too, does its job and exits.
            if (WindowsPlatform.TryRunAsHelper(args) is { } helperExitCode)
            {
                return helperExitCode;
            }

            addPlatform = AddWindows;
        }
        else
        {
            Console.Error.WriteLine("Meerkat does not run on this system yet.");
            return 1;
        }

        int exitCode;
        bool restart;
        using (new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirstInstance))
        {
            if (!isFirstInstance)
            {
                return 0;
            }

            App? app = null;
            exitCode = AppBuilder.Configure(() => app = new App(addPlatform))
                .UsePlatformDetect()
                .LogToTrace()
                .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
            restart = app?.RestartRequested == true;
        }

        // Only after the lock is gone can the next instance start without mistaking itself for a duplicate.
        if (restart && Environment.ProcessPath is { } executable)
        {
            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = false });
        }

        return exitCode;
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindows(IServiceCollection services) => services.AddWindowsPlatform();
}

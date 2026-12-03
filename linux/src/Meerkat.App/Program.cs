using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Meerkat.App.Diagnostics;
using Meerkat.App.Startup;
using Meerkat.Platform;
using Meerkat.Platform.Remote;
using Meerkat.Ssh;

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

        LaunchDecision launch;
        try
        {
            launch = AppLaunch.Start(args, AppPaths.ControlSocket, Console.Out);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Meerkat could not be started: {exception.Message}");
            return 1;
        }

        return launch.Instance is { } instance ? Run(args, instance, launch.Command) : launch.ExitCode;
    }

    private static int Run(string[] args, SingleInstance instance, RemoteCommand? command)
    {
        var errorLog = new ErrorLog(AppPaths.ErrorLogFile);
        var restart = new ApplicationRestart();
        var commands = new RemoteCommandQueue();
        int exitCode;
        using (instance)
        {
            // What was typed to start Meerkat comes first, then what others send while it is starting.
            if (command is { } requested)
            {
                commands.Receive(requested);
            }

            instance.Listen(commands.Receive, exception => errorLog.Write("Taking a command failed", exception));
            LeaveStartingDirectory(errorLog);
            try
            {
                exitCode = AppBuilder.Configure(() => new App(new AppHost(errorLog, restart, commands)))
                    .UsePlatformDetect()
                    // The class of the windows names the desktop entry, so the desktop knows whose they are.
                    // The file dialog of the desktop portal belongs to another process and opens below the panel. The
                    // GTK dialog is a window of Meerkat itself and stays above the window that asked for it.
                    .With(new X11PlatformOptions { WmClass = LinuxApplication.Id, UseDBusFilePicker = false })
                    .LogToTrace()
                    .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
            }
            catch (Exception exception)
            {
                errorLog.Write("Meerkat stopped unexpectedly", exception);
                Console.Error.WriteLine($"Meerkat stopped unexpectedly: {exception.Message}");
                return 1;
            }
        }

        // Only after the lock is gone can the next instance start without mistaking itself for a duplicate.
        if (restart.IsRequested)
        {
            Process.Start(new ProcessStartInfo(LinuxApplication.ExecutablePath) { UseShellExecute = false });
        }

        return exitCode;
    }

    // Whatever folder Meerkat was started in must not stay in use, nor be where relative paths lead.
    private static void LeaveStartingDirectory(ErrorLog errorLog)
    {
        try
        {
            Directory.SetCurrentDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            errorLog.Write("Changing to the home folder failed", exception);
        }
    }
}

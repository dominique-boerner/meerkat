using System.Diagnostics;
using System.Windows;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Hotkeys;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.Startup;
using Meerkat.App.Tray;
using Meerkat.App.Updates;
using Meerkat.App.Security;
using Meerkat.Platform;
using Meerkat.Platform.Windows;
using Meerkat.Ssh;
using Meerkat.Widgets.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Notes;
using Meerkat.Widgets.Server;
using Meerkat.Widgets.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = "Meerkat.SingleInstance";

    private Mutex? _singleInstanceMutex;
    private ServiceProvider? _services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            Shutdown();
            return;
        }

        // Nothing is created yet; the error log comes first, as where it is written depends on the system.
        _services = ConfigureServices();
        var errorLog = _services.GetRequiredService<ErrorLog>();

        // Widget code runs on the shell's dispatcher; a failing widget handler must not take the shell down.
        DispatcherUnhandledException += (_, args) =>
        {
            errorLog.Write("Unhandled dispatcher exception", args.Exception);
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            errorLog.Write("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        try
        {
            SetupRegistration.ForCurrentProcess().Refresh();
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Only what Windows lists as the installed version is off then; Meerkat itself is not affected.
            errorLog.Write("Updating the entry of the setup failed", exception);
        }

        try
        {
            await _services.GetRequiredService<OverlayShell>().StartAsync();
        }
        catch (Exception exception)
        {
            errorLog.Write("Startup failed", exception);
            MessageBox.Show(
                $"Meerkat could not be started:\n{exception.Message}",
                "Meerkat",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        var restartRequested = _services?.GetService<ApplicationRestart>()?.IsRequested == true;
        _services?.Dispose();
        _singleInstanceMutex?.Dispose();

        // Only after the lock is gone can the next instance start without mistaking itself for a duplicate.
        if (restartRequested && Environment.ProcessPath is { } executable)
        {
            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = false });
        }

        base.OnExit(e);
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        // The one place that knows the operating system; everything else asks Meerkat.Platform.
        services.AddWindowsPlatform();

        services.AddSingleton(provider => new ErrorLog(provider.GetRequiredService<IAppPaths>().ErrorLogFile));
        services.AddSingleton(provider => new SettingsService(provider.GetRequiredService<IAppPaths>().SettingsFile));
        services.AddSingleton<IWidgetSettingsStore>(provider => provider.GetRequiredService<SettingsService>());
        services.AddSingleton<OverlayState>();
        services.AddSingleton<IOverlayState>(provider => provider.GetRequiredService<OverlayState>());
        services.AddSingleton<ApplicationRestart>();
        services.AddSingleton<IAutostart>(_ => new RegistryAutostart(Environment.ProcessPath ?? throw new InvalidOperationException("The path of the running program is unknown.")));
        services.AddSingleton<IReleaseFeed, GitHubReleaseFeed>();
        services.AddSingleton<IUpdateInstaller>(_ => ExecutableSwapInstaller.ForCurrentProcess());
        services.AddSingleton(_ => UpdateEnvironment.ForCurrentProcess());
        services.AddSingleton<UpdateService>();
        services.AddSingleton<UpdateViewModel>();
        services.AddSingleton<StatusBarViewModel>();
        services.AddSingleton(provider => new PanelViewModel { Update = provider.GetRequiredService<UpdateViewModel>() });
        services.AddSingleton<OverlayCommands>();
        services.AddSingleton<IOverlayCommands>(provider => provider.GetRequiredService<OverlayCommands>());
        services.AddSingleton<WidgetReports>();
        services.AddSingleton<MeerkatApps>();
        services.AddSingleton(provider => provider.GetRequiredService<MeerkatApps>().For(MeerkatApps.BuiltIn));
        services.AddSingleton<HotkeyService>();
        services.AddSingleton<ICaptureWindows, ProcessCaptureWindows>();
        services.AddSingleton<CaptureExclusion>();
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<OverlayShell>();

        services.AddSingleton<IWidgetSecretStore>(_ => new CredentialManagerSecretStore());

        // Registered before the widgets, which otherwise bring a client that has nobody to ask about new host keys.
        services.AddSingleton<ISshClient>(_ => new OpenSshClient { ConfirmHostKey = HostKeyDialog.AskAsync });

        services.AddDockerWidget();
        services.AddGitWidget();
        services.AddServerWidget();
        services.AddServicesWidget();
        services.AddNotesWidget();

        // Loaded before anything is shown, but only created by the shell, which keeps a failing one apart.
        services.AddSingleton(provider => new PluginCatalog(
            provider.GetRequiredService<IAppPaths>().PluginDirectories,
            provider.GetRequiredService<ErrorLog>()));

        return services.BuildServiceProvider();
    }
}

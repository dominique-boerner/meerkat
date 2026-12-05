using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.Startup;
using Meerkat.App.Tray;
using Meerkat.App.Updates;
using Meerkat.Platform;
using Meerkat.Ssh;
using Meerkat.Widgets.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Notes;
using Meerkat.Widgets.Server;
using Meerkat.Widgets.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.App;

public sealed partial class App : Application
{
    private readonly Action<IServiceCollection>? _addPlatform;
    private ServiceProvider? _services;

    // For what loads the application without starting Meerkat, such as a designer.
    public App()
    {
    }

    /// <param name="addPlatform">Registers what the operating system does for the interfaces of Meerkat.Platform.</param>
    public App(Action<IServiceCollection> addPlatform) => _addPlatform = addPlatform;

    /// <summary>Whether Meerkat is to be started once more after it has ended, as after an update.</summary>
    public bool RestartRequested { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (_addPlatform is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += (_, _) => DisposeServices();
            Dispatcher.UIThread.Post(() => _ = StartAsync(_addPlatform, desktop));
        }
    }

    private async Task StartAsync(Action<IServiceCollection> addPlatform, IClassicDesktopStyleApplicationLifetime desktop)
    {
        ErrorLog? errorLog = null;
        try
        {
            // Nothing is created yet; the error log comes first, as where it is written depends on the system.
            _services = ConfigureServices(addPlatform);
            var log = errorLog = _services.GetRequiredService<ErrorLog>();

            // Widget code runs on the shell's dispatcher; a failing widget handler must not take the shell down.
            Dispatcher.UIThread.UnhandledException += (_, args) =>
            {
                log.Write("Unhandled dispatcher exception", args.Exception);
                args.Handled = true;
            };
            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                log.Write("Unobserved task exception", args.Exception);
                args.SetObserved();
            };

            RefreshInstallationRecord(_services, log);
            await _services.GetRequiredService<OverlayShell>().StartAsync();
        }
        catch (Exception exception)
        {
            errorLog?.Write("Startup failed", exception);
            var window = new StartupErrorWindow(exception.Message);
            window.Closed += (_, _) => desktop.Shutdown(1);
            window.Show();
        }
    }

    private static void RefreshInstallationRecord(ServiceProvider services, ErrorLog errorLog)
    {
        try
        {
            services.GetRequiredService<IInstallationRecord>().Refresh(services.GetRequiredService<UpdateEnvironment>().InstalledVersion);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Only what the system lists as the installed version is off then; Meerkat itself is not affected.
            errorLog.Write("Updating the entry of the setup failed", exception);
        }
    }

    private void DisposeServices()
    {
        RestartRequested = _services?.GetService<ApplicationRestart>()?.IsRequested == true;
        _services?.Dispose();
        _services = null;
    }

    private static ServiceProvider ConfigureServices(Action<IServiceCollection> addPlatform)
    {
        var services = new ServiceCollection();

        // The one thing that differs from system to system; everything else asks Meerkat.Platform.
        addPlatform(services);

        services.AddSingleton(provider => new ErrorLog(provider.GetRequiredService<IAppPaths>().ErrorLogFile));
        services.AddSingleton(provider => new SettingsService(provider.GetRequiredService<IAppPaths>().SettingsFile));
        services.AddSingleton<IWidgetSettingsStore>(provider => provider.GetRequiredService<SettingsService>());
        services.AddSingleton<OverlayState>();
        services.AddSingleton<IOverlayState>(provider => provider.GetRequiredService<OverlayState>());
        services.AddSingleton<ApplicationRestart>();
        services.AddSingleton<IReleaseFeed, GitHubReleaseFeed>();
        services.AddSingleton(provider => UpdateEnvironment.ForCurrentProcess(provider.GetRequiredService<IAppPaths>().UpdateStagingDirectory));
        services.AddSingleton<UpdateService>();
        services.AddSingleton<UpdateViewModel>();
        services.AddSingleton<StatusBarViewModel>();
        services.AddSingleton(provider => new PanelViewModel { Update = provider.GetRequiredService<UpdateViewModel>() });
        services.AddSingleton<OverlayCommands>();
        services.AddSingleton<IOverlayCommands>(provider => provider.GetRequiredService<OverlayCommands>());
        services.AddSingleton<WidgetReports>();
        services.AddSingleton<MeerkatApps>();
        services.AddSingleton(provider => provider.GetRequiredService<MeerkatApps>().For(MeerkatApps.BuiltIn));
        services.AddSingleton<WidgetMachineActions>();
        services.AddSingleton<IWidgetMachineActions>(provider => provider.GetRequiredService<WidgetMachineActions>());
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<OverlayShell>();

        // Registered before the widgets, which otherwise bring a client of their own. Nobody is asked about
        // a new host key yet: the dialog for it is not ported, so such a key is refused.
        services.AddSingleton<ISshClient>(_ => new OpenSshClient());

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

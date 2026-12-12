using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Meerkat.Abstractions;
using Meerkat.App.Accounts;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Security;
using Meerkat.App.Settings;
using Meerkat.App.Startup;
using Meerkat.App.Tray;
using Meerkat.App.Updates;
using Meerkat.Platform;
using Meerkat.Platform.Remote;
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
    private readonly SingleInstance? _instance;
    private readonly RemoteCommand? _firstCommand;
    private readonly string? _startupError;
    private ServiceProvider? _services;

    // For what loads the application without starting Meerkat, such as a designer.
    public App()
    {
    }

    /// <param name="addPlatform">Registers what the operating system does for the interfaces of Meerkat.Platform.</param>
    /// <param name="instance">The place of the one running Meerkat, over which it takes commands; whoever starts the application keeps it.</param>
    /// <param name="firstCommand">What the start of Meerkat asked for, to be done once it is up.</param>
    public App(Action<IServiceCollection> addPlatform, SingleInstance? instance = null, RemoteCommand? firstCommand = null)
    {
        _addPlatform = addPlatform;
        _instance = instance;
        _firstCommand = firstCommand;
    }

    /// <summary>For a start that cannot go on: the application only says why, and ends.</summary>
    public App(string startupError) => _startupError = startupError;

    /// <summary>Whether Meerkat is to be started once more after it has ended, as after an update.</summary>
    public bool RestartRequested { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (_startupError is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime failed)
        {
            var window = new StartupErrorWindow(_startupError);
            window.Closed += (_, _) => failed.Shutdown(1);
            window.Show();
            return;
        }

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
            var shell = _services.GetRequiredService<OverlayShell>();
            await shell.StartAsync();

            // Commands arrive on a thread of the pool; the shell is of the UI thread.
            _instance?.Listen(
                command => Dispatcher.UIThread.InvokeAsync(() => shell.Run(command)).GetTask(),
                exception => log.Write("A command of a second start failed", exception));
            if (_firstCommand is { } command)
            {
                shell.Run(command);
            }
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

    // Next to the folder of the plugins, so that moving a plugin in is a rename and not a copy.
    private static string PluginStaging(IAppPaths paths) =>
        Path.Combine(Path.GetDirectoryName(paths.UserPluginDirectory)!, "plugins-waiting");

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
        // Where Meerkat hands a download over instead of installing it, the file is another than the archive for Windows.
        services.AddSingleton<IReleaseFeed>(provider => provider.GetRequiredService<IUpdateHandOver>() is { IsSupported: true } handOver
            ? new GitHubReleaseFeed(assetName: handOver.AssetName)
            : new GitHubReleaseFeed());
        services.AddSingleton<IPluginListSource, WebPluginListSource>();
        services.AddSingleton<IPluginDownloadSource, WebPluginDownloadSource>();
        services.AddSingleton(provider =>
        {
            var accounts = provider.GetRequiredService<AccountRegistry>();
            var tokens = new PluginListTokens(
                provider.GetRequiredService<IWidgetSecretStore>(),
                provider.GetRequiredService<IWidgetSettingsStore>(),
                accounts);
            accounts.AddUses(tokens.Used);
            return tokens;
        });
        services.AddSingleton(provider => new PluginInstaller(
            provider.GetRequiredService<IPluginDownloadSource>(),
            PluginStaging(provider.GetRequiredService<IAppPaths>()),
            provider.GetRequiredService<PluginListTokens>(),
            provider.GetRequiredService<IAppPaths>().UserPluginDirectory));
        // Next to the folder of the plugins, with the rest of what Meerkat keeps for the user.
        services.AddSingleton<IPluginListStore>(provider => new FilePluginListStore(
            Path.Combine(Path.GetDirectoryName(provider.GetRequiredService<IAppPaths>().UserPluginDirectory)!, "plugin-list.xml")));
        // Does nothing until the user switches on that plugins are kept up to date.
        services.AddSingleton(provider =>
        {
            var plugins = provider.GetRequiredService<PluginCatalog>();
            return new PluginUpdateService(
                provider.GetRequiredService<IPluginListSource>(),
                provider.GetRequiredService<IPluginListStore>(),
                provider.GetRequiredService<PluginInstaller>(),
                provider.GetRequiredService<SettingsService>(),
                () => plugins.Plugins.Select(plugin => (plugin.Name, plugin.Version)),
                PluginDescription.CurrentPlatform,
                PluginContract.Offered[PluginContract.WidgetAssemblyName].Major,
                provider.GetRequiredService<PluginListTokens>(),
                provider.GetRequiredService<ErrorLog>());
        });
        services.AddSingleton(provider => UpdateEnvironment.ForCurrentProcess(provider.GetRequiredService<IAppPaths>().UpdateStagingDirectory));
        services.AddSingleton<UpdateService>();
        services.AddSingleton<UpdateViewModel>();
        services.AddSingleton<StatusBarViewModel>();
        services.AddSingleton(provider => new PanelViewModel { Update = provider.GetRequiredService<UpdateViewModel>() });
        services.AddSingleton<OverlayCommands>();
        services.AddSingleton<IOverlayCommands>(provider => provider.GetRequiredService<OverlayCommands>());
        services.AddSingleton<WidgetReports>();
        services.AddSingleton<WidgetMachineActions>();
        services.AddSingleton<AccountRegistry>();

        // The apps add to the one list of machine actions that the shell fills and widgets read.
        services.AddSingleton(provider => new MeerkatApps(
            provider.GetRequiredService<WidgetReports>(),
            provider.GetRequiredService<ErrorLog>(),
            provider.GetRequiredService<WidgetMachineActions>(),
            provider.GetRequiredService<AccountRegistry>()));
        services.AddSingleton(provider => provider.GetRequiredService<MeerkatApps>().For(MeerkatApps.BuiltIn));

        // Plugins built against the contracts 2.0 still ask for the service by its earlier name.
#pragma warning disable CS0618
        services.AddSingleton<IWidgetMachineActions>(provider => provider.GetRequiredService<WidgetMachineActions>());
#pragma warning restore CS0618
        services.AddSingleton<TrayIconService>();
        services.AddSingleton<OverlayShell>();

        // Registered before the widgets, which otherwise bring a client that has nobody to ask about new host keys.
        services.AddSingleton<ISshClient>(_ => new OpenSshClient { ConfirmHostKey = HostKeyDialog.AskAsync });

        services.AddDockerWidget();
        services.AddGitWidget();
        services.AddServerWidget();
        services.AddServicesWidget();
        services.AddNotesWidget();

        // Loaded before anything is shown, but only created by the shell, which keeps a failing one apart.
        services.AddSingleton(provider =>
        {
            var paths = provider.GetRequiredService<IAppPaths>();
            var settings = provider.GetRequiredService<SettingsService>();
            var errorLog = provider.GetRequiredService<ErrorLog>();

            // What the user asked to remove goes now, while nothing of it is in use.
            // And what was fetched moves in.
            PluginChanges.Apply(settings, paths.UserPluginDirectory, errorLog, PluginStaging(paths));
            return new PluginCatalog(paths.PluginDirectories, errorLog, settings.Current.DisabledPlugins);
        });

        return services.BuildServiceProvider();
    }
}

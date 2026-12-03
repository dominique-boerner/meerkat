using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Hotkeys;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Security;
using Meerkat.App.Settings;
using Meerkat.App.Startup;
using Meerkat.App.Tray;
using Meerkat.Platform;
using Meerkat.Platform.Hotkeys;
using Meerkat.Platform.Remote;
using Meerkat.Platform.Secrets;
using Meerkat.Platform.Startup;
using Meerkat.Ssh;
using Meerkat.Widgets.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Notes;
using Meerkat.Widgets.Server;
using Meerkat.Widgets.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.App;

/// <summary>What exists before the application and outlives it.</summary>
public sealed record AppHost(ErrorLog ErrorLog, ApplicationRestart Restart, RemoteCommandQueue Commands);

public sealed partial class App : Application
{
    private readonly AppHost? _host;
    private readonly List<PosixSignalRegistration> _signals = [];
    private ServiceProvider? _services;

    public App()
    {
    }

    public App(AppHost host) => _host = host;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (_host is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += (_, _) => DisposeServices();
            Dispatcher.UIThread.Post(() => _ = StartAsync(_host, desktop));
        }
    }

    private async Task StartAsync(AppHost host, IClassicDesktopStyleApplicationLifetime desktop)
    {
        var errorLog = host.ErrorLog;

        // Widget code runs on the shell's dispatcher; a failing widget handler must not take the shell down.
        Dispatcher.UIThread.UnhandledException += (_, args) =>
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
            InstallDesktopEntry(errorLog);
            _services = ConfigureServices(host, () => desktop.Shutdown());
            var shell = _services.GetRequiredService<OverlayShell>();
            ExitOnSignals(shell);
            await shell.StartAsync();
            host.Commands.Attach(command => Dispatcher.UIThread.Post(() => shell.Execute(command)));
        }
        catch (Exception exception)
        {
            errorLog.Write("Startup failed", exception);
            var window = new StartupErrorWindow(exception.Message);
            window.Closed += (_, _) => desktop.Shutdown(1);
            window.Show();
        }
    }

    // The portal for global hotkeys only talks to an application it finds a desktop entry for.
    private static void InstallDesktopEntry(ErrorLog errorLog)
    {
        try
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "meerkat.svg");
            DesktopEntry.Install(LinuxApplication.ExecutablePath, File.Exists(icon) ? icon : null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            errorLog.Write("Writing the desktop entry failed", exception);
        }
    }

    // Signing out or "kill" end Meerkat the same way as its own menu does, so widgets can store what they hold.
    private void ExitOnSignals(OverlayShell shell)
    {
        foreach (var signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGHUP })
        {
            _signals.Add(PosixSignalRegistration.Create(signal, context =>
            {
                context.Cancel = true;
                Dispatcher.UIThread.Post(() => shell.Execute(RemoteCommand.Quit));
            }));
        }
    }

    private void DisposeServices()
    {
        _signals.ForEach(signal => signal.Dispose());
        _signals.Clear();
        _services?.Dispose();
        _services = null;
    }

    internal static ServiceProvider ConfigureServices(AppHost host, Action shutdown) => CreateServices(host, shutdown).BuildServiceProvider();

    /// <summary>What the application is made of; apart from the building, so that a test can put stand-ins in place.</summary>
    internal static IServiceCollection CreateServices(AppHost host, Action shutdown)
    {
        var errorLog = host.ErrorLog;
        var services = new ServiceCollection();

        services.AddSingleton(errorLog);
        services.AddSingleton(_ => new SettingsService(AppPaths.SettingsFile));
        services.AddSingleton<IWidgetSettingsStore>(provider => provider.GetRequiredService<SettingsService>());
        services.AddSingleton<OverlayState>();
        services.AddSingleton<IOverlayState>(provider => provider.GetRequiredService<OverlayState>());
        services.AddSingleton(host.Restart);
        services.AddSingleton<IAutostart>(_ => new XdgAutostart(LinuxApplication.ExecutablePath));
        services.AddSingleton<StatusBarViewModel>();
        services.AddSingleton(_ => new PanelViewModel());
        services.AddSingleton<OverlayCommands>();
        services.AddSingleton<IOverlayCommands>(provider => provider.GetRequiredService<OverlayCommands>());
        services.AddSingleton<WidgetReports>();
        services.AddSingleton<MeerkatApps>();
        services.AddSingleton(provider => provider.GetRequiredService<MeerkatApps>().For(MeerkatApps.BuiltIn));
        services.AddSingleton(_ => new HotkeyService(PortalGlobalShortcuts.Create(), errorLog, action => Dispatcher.UIThread.Post(action)));
        services.AddSingleton<IWindowSystem>(_ => X11WindowSystem.Create(errorLog));
        services.AddSingleton<TrayIconService>();
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<OverlayShell>(provider, shutdown));

        services.AddSingleton<IWidgetSecretStore>(_ => new ReportingSecretStore(
            new SecretServiceSecretStore(log: message => errorLog.Write("Secret store", new SecretStoreException(message)))));

        // Registered before the widgets, which otherwise bring a client that has nobody to ask about new host keys.
        services.AddSingleton<ISshClient>(provider => new OpenSshClient
        {
            ConfirmHostKey = (offer, cancellationToken) =>
                HostKeyWindow.AskAsync(offer.Host, offer.Fingerprints, provider.GetRequiredService<IWindowSystem>(), cancellationToken),
        });

        services.AddDockerWidget();
        services.AddGitWidget();
        services.AddServerWidget();
        services.AddServicesWidget();
        services.AddNotesWidget();

        // Loaded before anything is shown, but only created by the shell, which keeps a failing one apart.
        services.AddSingleton(_ => new PluginCatalog(AppPaths.PluginDirectories, errorLog, new PluginApprovals(AppPaths.PluginApprovalsFile, errorLog)));

        return services;
    }
}

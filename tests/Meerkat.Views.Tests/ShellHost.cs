using Avalonia.Logging;
using Meerkat.Abstractions;
using Meerkat.App;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.Tray;
using Meerkat.Platform;
using Meerkat.Platform.Remote;
using Meerkat.Ssh;
using Meerkat.Tests.App;
using Meerkat.Tests.Server;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Views.Tests;

/// <summary>
/// Everything a shell needs to start in a test: settings in a folder of its own, the view models of
/// the bar and the panel, and a system that does nothing but can be asked what it was told. A test
/// gives the widgets, starts the shell and then acts as a user does: on the bar, on the panel, or with
/// the commands a second start of Meerkat sends.
/// </summary>
internal sealed class ShellHost : IDisposable
{
    private readonly UpdateTestContext _updates = new();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));

    public ShellHost() => Panel = new PanelViewModel { Update = _updates.ViewModel };

    public SettingsService Settings => _updates.Settings;

    public OverlayState State { get; } = new();

    public StatusBarViewModel StatusBar { get; } = new();

    public PanelViewModel Panel { get; }

    public FakeShortcuts Shortcuts { get; } = new();

    public FakeNotifications Notifications { get; } = new();

    /// <summary>What the file of the settings holds right now, read as a start of Meerkat reads it.</summary>
    public OverlaySettings Stored
    {
        get
        {
            using var service = new SettingsService(Settings.FilePath);
            return service.Current;
        }
    }

    /// <summary>Changes the file as somebody with an editor does, behind the back of the Meerkat that runs, which then finds it changed.</summary>
    public void EditFile(Action<OverlaySettings> edit)
    {
        Settings.Save();
        using (var editor = new SettingsService(Settings.FilePath))
        {
            edit(editor.Current);
            editor.Save();
        }

        Xunit.Assert.True(Settings.ReloadIfChanged());
    }

    /// <summary>Begins with the file another start of Meerkat left behind.</summary>
    public void TakeFileOf(ShellHost earlier)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Settings.FilePath)!);
        File.Copy(earlier.Settings.FilePath, Settings.FilePath, overwrite: true);
        Settings.ReloadIfChanged();
    }

    public OverlayShell Create(params IOverlayWidget[] widgets)
    {
        // Until a first widget runs the panel has no tab, which Avalonia complains about. That is how the
        // shell starts and not what is tested; the sink is put back by Headless.Run.
        Logger.Sink = null;

        var paths = new FakePaths(_directory);
        var errorLog = new ErrorLog(paths.ErrorLogFile);
        var reports = new WidgetReports(errorLog);
        var machineActions = new WidgetMachineActions(errorLog);
        var apps = new MeerkatApps(reports, errorLog, machineActions);
        var store = new FakeStore();

        return new OverlayShell(
            Settings,
            State,
            StatusBar,
            Panel,
            new OverlayCommands(errorLog),
            reports,
            apps,
            machineActions,
            new Meerkat.App.Accounts.AccountRegistry(store, store),
            widgets,
            Shortcuts,
            new TrayIconService(State, _updates.ViewModel),
            _updates.Service,
            _updates.ViewModel,
            new ApplicationRestart(),
            new NoSystem(),
            new MachineRegistry(store, store),
            new FakeSshClient(),
            new PluginCatalog([]),
            new NoPluginList(),
            new FilePluginListStore(Path.Combine(_directory, "plugin-list.xml")),
            new PluginInstaller(new WebPluginDownloadSource(), Path.Combine(_directory, "plugins-waiting")),
            new PluginListTokens(store),
            new PluginUpdateService(
                new NoPluginList(),
                null,
                new PluginInstaller(new WebPluginDownloadSource(), Path.Combine(_directory, "plugins-waiting")),
                Settings,
                () => [],
                PluginDescription.CurrentPlatform,
                2),
            new ServiceCollection().AddSingleton(apps).BuildServiceProvider(),
            new NoSystem(),
            new NoOverlayWindows(),
            new NoSystem(),
            new NoSystem(),
            new FakeSystemAnimations { AreEnabled = false },
            Notifications,
            paths,
            errorLog);
    }

    /// <summary>Ends the shell as the command "quit" of a second start does.</summary>
    public static void Quit(OverlayShell shell)
    {
        shell.Run(RemoteCommand.Quit);
        Headless.Settle();
    }

    public void Dispose()
    {
        _updates.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    internal sealed class FakeShortcuts : IGlobalShortcuts
    {
        /// <summary>The ids of every call, in the order they came.</summary>
        public List<string[]> Asked { get; } = [];

        public ShortcutAssignment Assignment => ShortcutAssignment.BySystem;

        public event EventHandler<ShortcutActivatedEventArgs>? Activated;

        public Task<IReadOnlyList<ShortcutBinding>> BindAsync(IReadOnlyList<GlobalShortcut> shortcuts, CancellationToken cancellationToken = default)
        {
            Asked.Add([.. shortcuts.Select(shortcut => shortcut.Id)]);
            return Task.FromResult<IReadOnlyList<ShortcutBinding>>(
                [.. shortcuts.Select(shortcut => new ShortcutBinding(shortcut.Id, shortcut.PreferredGesture))]);
        }

        public IDisposable Suspend() => throw new NotSupportedException();

        public void Press(string id) => Activated?.Invoke(this, new ShortcutActivatedEventArgs(id));
    }

    /// <summary>The notifications of the system: off unless a test says the system has them, and then kept to be read.</summary>
    internal sealed class FakeNotifications : IDesktopNotifications
    {
        public bool IsSupported { get; set; }

        public List<(string Title, string Message)> Shown { get; } = [];

        public Task ShowAsync(string title, string message, CancellationToken cancellationToken = default)
        {
            Shown.Add((title, message));
            return Task.CompletedTask;
        }
    }

    // What the shell asks of the system besides, none of which matters to a test.
    private sealed class NoSystem : IAutostart, IScreenCaptureExclusion, IMonitorNames, IPointerPosition
    {
        public bool IsEnabled => false;

        public bool IsSupported => false;

        public PixelPosition? Current => null;

        public void SetEnabled(bool isEnabled)
        {
        }

        public string? NameAt(PixelRectangle bounds) => null;
    }

    /// <summary>No test reads a list of plugins from the web.</summary>
    private sealed class NoPluginList : IPluginListSource
    {
        public Task<string> ReadAsync(Uri address, string? token, CancellationToken cancellationToken) =>
            Task.FromException<string>(new InvalidOperationException("A test does not read a list of plugins."));
    }

    private sealed class FakePaths(string directory) : IAppPaths
    {
        public string SettingsFile => Path.Combine(directory, "settings.json");

        public string ErrorLogFile => Path.Combine(directory, "error.log");

        public string UserPluginDirectory => Path.Combine(directory, "plugins");

        public IReadOnlyList<string> PluginDirectories => [];

        public string UpdateStagingDirectory => Path.Combine(directory, "updates");

        public string ControlSocket => Path.Combine(directory, "control.sock");
    }
}

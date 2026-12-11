using Avalonia;
using Avalonia.Controls;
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

/// <summary>The shortcuts the shell hands to the system while it starts its widgets.</summary>
public sealed class OverlayShellShortcutsTests : IDisposable
{
    private readonly UpdateTestContext _updates = new();
    private readonly FakeShortcuts _shortcuts = new();
    private readonly StatusBarViewModel _statusBar = new();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _updates.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public Task Start_AsksForTheSameShortcutsBeforeAndAfterTheWidgetsRun() => Headless.Run(async () =>
    {
        var first = new ShortcutWidget("first");
        var off = new ShortcutWidget("off");
        _updates.Settings.Current.DisabledWidgets.Add(off.Id);
        var shell = CreateShell(first, off);

        await shell.StartAsync();

        Assert.True(_shortcuts.Asked.Count > 1);
        Assert.All(_shortcuts.Asked, asked => Assert.Equal(_shortcuts.Asked[0], asked));
        Assert.Contains("first/capture", _shortcuts.Asked[0]);
        Assert.DoesNotContain("off/capture", _shortcuts.Asked[0]);
        Quit(shell);
    });

    [Fact]
    public Task AShortcutOfAWidget_DoesNothingBeforeTheWidgetRuns() => Headless.Run(async () =>
    {
        var starting = new TaskCompletionSource();
        var slow = new ShortcutWidget("slow") { Starting = starting.Task };
        var waiting = new ShortcutWidget("waiting");
        var shell = CreateShell(slow, waiting);

        var start = shell.StartAsync();
        _shortcuts.Press("waiting/capture");

        Assert.Equal(0, waiting.Pressed);

        starting.SetResult();
        await start;
        _shortcuts.Press("waiting/capture");

        Assert.Equal(1, waiting.Pressed);
        Quit(shell);
    });

    private static void Quit(OverlayShell shell)
    {
        shell.Run(RemoteCommand.Quit);
        Headless.Settle();
    }

    [Fact]
    public Task ThePin_ChangesWhetherMeerkatStaysInFront_AndTheSettingsKeepIt() => Headless.Run(async () =>
    {
        var shell = CreateShell(new ShortcutWidget("first"));
        await shell.StartAsync();
        Assert.True(_statusBar.IsPinned);

        _statusBar.TogglePinCommand.Execute(null);

        Assert.False(_statusBar.IsPinned);
        Assert.False(_updates.Settings.Current.AlwaysOnTop);

        _statusBar.TogglePinCommand.Execute(null);

        Assert.True(_statusBar.IsPinned);
        Assert.True(_updates.Settings.Current.AlwaysOnTop);
    });

    [Fact]
    public Task TheHandleOfTheOpenPanel_MovesTheBarThePanelGrowsOutOf_AndTheSettingsKeepIt() => Headless.Run(async () =>
    {
        var shell = CreateShell(new ShortcutWidget("first"));
        await shell.StartAsync();
        shell.Run(RemoteCommand.TogglePanel);
        Headless.Settle();
        var current = _updates.Settings.Current;
        Assert.Equal((StatusBarPlacement.DefaultX, StatusBarPlacement.DefaultY), (current.StatusBarX, current.StatusBarY));

        // From the top right corner towards the middle of the screen.
        var taken = new PixelPoint(1500, 20);
        shell.BeginPanelMove(taken);
        shell.MovePanel(new PixelPoint(taken.X - 400, taken.Y + 300));

        Assert.InRange(current.StatusBarX, 0.1, 0.9);
        Assert.InRange(current.StatusBarY, 0.1, 0.9);
        var (x, y) = (current.StatusBarX, current.StatusBarY);

        // Brought back to where it was taken, it is where it was.
        shell.MovePanel(taken);
        Assert.Equal((StatusBarPlacement.DefaultX, StatusBarPlacement.DefaultY), (current.StatusBarX, current.StatusBarY));

        shell.MovePanel(new PixelPoint(taken.X - 400, taken.Y + 300));
        shell.SavePanelMove();
        var stored = new SettingsService(_updates.Settings.FilePath).Current;
        Assert.Equal((x, y), (stored.StatusBarX, stored.StatusBarY));

        // Without the handle taken, nothing moves.
        shell.MovePanel(taken);
        Assert.Equal((x, y), (current.StatusBarX, current.StatusBarY));
        Quit(shell);
    });

    private OverlayShell CreateShell(params IOverlayWidget[] widgets)
    {
        // Until a first widget runs the panel has no tab, which Avalonia complains about. That is how the
        // shell starts and not what is tested here; the sink is put back by Headless.Run.
        Logger.Sink = null;

        var paths = new FakePaths(_directory);
        var errorLog = new ErrorLog(paths.ErrorLogFile);
        var state = new OverlayState();
        var reports = new WidgetReports(errorLog);
        var machineActions = new WidgetMachineActions(errorLog);
        var apps = new MeerkatApps(reports, errorLog, machineActions);
        var store = new FakeStore();

        return new OverlayShell(
            _updates.Settings,
            state,
            _statusBar,
            new PanelViewModel { Update = _updates.ViewModel },
            new OverlayCommands(errorLog),
            reports,
            apps,
            machineActions,
            new Meerkat.App.Accounts.AccountRegistry(store, store),
            widgets,
            _shortcuts,
            new TrayIconService(state, _updates.ViewModel),
            _updates.Service,
            _updates.ViewModel,
            new ApplicationRestart(),
            new NoSystem(),
            new MachineRegistry(store, store),
            new FakeSshClient(),
            new PluginCatalog([]),
            new WebPluginListSource(),
            new FilePluginListStore(Path.Combine(_directory, "plugin-list.xml")),
            new PluginInstaller(new WebPluginDownloadSource(), Path.Combine(_directory, "plugins-waiting")),
            new PluginListTokens(store),
            new ServiceCollection().AddSingleton(apps).BuildServiceProvider(),
            new NoSystem(),
            new NoOverlayWindows(),
            new NoSystem(),
            new NoSystem(),
            new FakeSystemAnimations { AreEnabled = false },
            new NoSystem(),
            paths,
            errorLog);
    }

    private sealed class ShortcutWidget(string id) : IOverlayWidget
    {
        public string Id => id;

        public string Title => id;

        public Control View { get; } = new TextBlock();

        public Task Starting { get; init; } = Task.CompletedTask;

        public int Pressed { get; private set; }

        public IReadOnlyList<WidgetHotkey> Hotkeys =>
            [new WidgetHotkey("capture", "Capture", id == "waiting" ? "Ctrl+Alt+W" : "Ctrl+Alt+K", () => Pressed++)];

        public Task StartAsync(CancellationToken cancellationToken) => Starting;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeShortcuts : IGlobalShortcuts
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

    // What the shell asks of the system besides, none of which matters here.
    private sealed class NoSystem : IAutostart, IScreenCaptureExclusion, IMonitorNames, IPointerPosition, IDesktopNotifications
    {
        public bool IsEnabled => false;

        public bool IsSupported => false;

        public PixelPosition? Current => null;

        public void SetEnabled(bool isEnabled)
        {
        }

        public string? NameAt(PixelRectangle bounds) => null;

        public Task ShowAsync(string title, string message, CancellationToken cancellationToken = default) => Task.CompletedTask;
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

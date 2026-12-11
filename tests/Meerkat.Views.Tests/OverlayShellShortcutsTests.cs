using Avalonia;
using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.App.Overlay;
using Meerkat.Platform.Remote;

namespace Meerkat.Views.Tests;

/// <summary>The shortcuts the shell hands to the system while it starts its widgets.</summary>
public sealed class OverlayShellShortcutsTests : IDisposable
{
    private readonly ShellHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public Task Start_AsksForTheSameShortcutsBeforeAndAfterTheWidgetsRun() => Headless.Run(async () =>
    {
        var first = new ShortcutWidget("first");
        var off = new ShortcutWidget("off");
        _host.Settings.Current.DisabledWidgets.Add(off.Id);
        var shell = _host.Create(first, off);

        await shell.StartAsync();

        Assert.True(_host.Shortcuts.Asked.Count > 1);
        Assert.All(_host.Shortcuts.Asked, asked => Assert.Equal(_host.Shortcuts.Asked[0], asked));
        Assert.Contains("first/capture", _host.Shortcuts.Asked[0]);
        Assert.DoesNotContain("off/capture", _host.Shortcuts.Asked[0]);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task AShortcutOfAWidget_DoesNothingBeforeTheWidgetRuns() => Headless.Run(async () =>
    {
        var starting = new TaskCompletionSource();
        var slow = new ShortcutWidget("slow") { Starting = starting.Task };
        var waiting = new ShortcutWidget("waiting");
        var shell = _host.Create(slow, waiting);

        var start = shell.StartAsync();
        _host.Shortcuts.Press("waiting/capture");

        Assert.Equal(0, waiting.Pressed);

        starting.SetResult();
        await start;
        _host.Shortcuts.Press("waiting/capture");

        Assert.Equal(1, waiting.Pressed);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task ThePin_ChangesWhetherMeerkatStaysInFront_AndTheSettingsKeepIt() => Headless.Run(async () =>
    {
        var shell = _host.Create(new ShortcutWidget("first"));
        await shell.StartAsync();
        Assert.True(_host.StatusBar.IsPinned);

        _host.StatusBar.TogglePinCommand.Execute(null);

        Assert.False(_host.StatusBar.IsPinned);
        Assert.False(_host.Settings.Current.AlwaysOnTop);

        _host.StatusBar.TogglePinCommand.Execute(null);

        Assert.True(_host.StatusBar.IsPinned);
        Assert.True(_host.Settings.Current.AlwaysOnTop);
    });

    [Fact]
    public Task TheHandleOfTheOpenPanel_MovesTheBarThePanelGrowsOutOf_AndTheSettingsKeepIt() => Headless.Run(async () =>
    {
        var shell = _host.Create(new ShortcutWidget("first"));
        await shell.StartAsync();
        shell.Run(RemoteCommand.TogglePanel);
        Headless.Settle();
        var current = _host.Settings.Current;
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
        var stored = _host.Stored;
        Assert.Equal((x, y), (stored.StatusBarX, stored.StatusBarY));

        // Without the handle taken, nothing moves.
        shell.MovePanel(taken);
        Assert.Equal((x, y), (current.StatusBarX, current.StatusBarY));
        ShellHost.Quit(shell);
    });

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
}

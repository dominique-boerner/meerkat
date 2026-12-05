using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Edge;
using Meerkat.App.Hotkeys;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.App.Startup;
using Meerkat.Platform.Remote;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Meerkat.App.Linux.Tests;

/// <summary>The shell as the application builds it, with stand-ins for what reaches into the desktop.</summary>
public sealed class OverlayShellTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly FakeWindowSystem _windows = new();
    private readonly FakeShortcuts _desktop = new();
    private readonly FakeWidget _widget = new();
    private readonly FakeClock _clock = new();
    private readonly List<string> _announced = [];
    private bool _isShutDown;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public Task EveryPartOfTheApplication_CanBeBuilt() => Headless.RunAsync(() =>
    {
        var services = CreateServices();
        using var provider = services.BuildServiceProvider();

        Assert.Equal(["docker", "git", "server", "services", "notes"], provider.GetServices<IOverlayWidget>().Select(widget => widget.Id));
        Assert.NotNull(provider.GetRequiredService<OverlayShell>());
    });

    [Fact]
    public Task TheShell_ShowsTheBarAndAnswersTheCommandsOfASecondStart() => RunShellAsync(async (shell, provider) =>
    {
        var state = provider.GetRequiredService<OverlayState>();
        Assert.True(state.IsVisible);
        Assert.True(shell.StatusBarWindow!.IsVisible);
        Assert.True(_widget.IsRunning);
        Assert.Contains((shell.StatusBarWindow, OverlayWindowKind.StatusBar), _windows.Configured);

        shell.Execute(RemoteCommand.TogglePanel);
        Headless.Settle();
        Assert.True(state.IsPanelOpen);
        Assert.True(shell.PanelWindow!.IsVisible);
        Assert.Contains(shell.PanelWindow, _windows.Activated);

        shell.Execute(RemoteCommand.Search);
        Headless.Settle();
        Assert.True(shell.PaletteWindow!.IsVisible);
        shell.PaletteWindow.Close();
        Assert.Null(shell.PaletteWindow);

        shell.Execute(RemoteCommand.ToggleVisibility);
        Headless.Settle();
        Assert.False(state.IsVisible);
        Assert.False(state.IsPanelOpen);
        Assert.False(shell.StatusBarWindow.IsVisible);
        Assert.False(shell.PanelWindow.IsVisible);

        shell.Execute(RemoteCommand.ToggleVisibility);
        Assert.True(shell.StatusBarWindow.IsVisible);

        // The widget that takes notes is not there.
        shell.Execute(RemoteCommand.CaptureNote);
        await Task.Yield();
        Assert.False(_isShutDown);
    });

    [Fact]
    public Task TheHotkeysOfShellAndWidgets_AreAskedForAndWork() => RunShellAsync(async (shell, provider) =>
    {
        var state = provider.GetRequiredService<OverlayState>();
        await UntilAsync(() => state.PanelHotkeyText.Length > 0);

        Assert.Equal(
            ["toggle-panel", "toggle-visibility", "search-actions", "fake/poke"],
            Assert.Single(_desktop.Requests).Select(shortcut => shortcut.Id));
        Assert.Equal("Meta+M", state.PanelHotkeyText);
        Assert.Equal("Details (Meta+M)", provider.GetRequiredService<StatusBarViewModel>().DetailsToolTip);

        _desktop.Press("fake/poke");
        _desktop.Press("toggle-panel");
        await UntilAsync(() => state.IsPanelOpen);
        Assert.Equal(1, _widget.Pokes);
    });

    [Fact]
    public Task TheSettings_OpenOnceAndShowWhatTheDesktopAssigned() => RunShellAsync(async (shell, provider) =>
    {
        var state = provider.GetRequiredService<OverlayState>();
        await UntilAsync(() => state.PanelHotkeyText.Length > 0);

        provider.GetRequiredService<OverlayCommands>().OpenSettings();
        Headless.Settle(shell.SettingsWindow);
        var window = shell.SettingsWindow!;
        var viewModel = Assert.IsType<SettingsViewModel>(window.DataContext);

        provider.GetRequiredService<OverlayCommands>().OpenSettings();
        Assert.Same(window, shell.SettingsWindow);
        Assert.False(viewModel.CanHideFromScreenCapture);
        Assert.Contains("keys", viewModel.HotkeyInfo, StringComparison.Ordinal);
        Assert.StartsWith("No keys are assigned yet to: ", viewModel.HotkeyWarning, StringComparison.Ordinal);
        window.Close();
        Assert.Null(shell.SettingsWindow);
    });

    [Fact]
    public Task Quitting_StopsTheWidgetsAndEndsTheApplication() => RunShellAsync(async (shell, provider) =>
    {
        shell.Execute(RemoteCommand.TogglePanel);
        shell.Execute(RemoteCommand.Quit);
        await UntilAsync(() => _isShutDown);

        Assert.False(_widget.IsRunning);
        Assert.False(shell.StatusBarWindow!.IsVisible);
        Assert.False(shell.PanelWindow!.IsVisible);
    });

    [Fact]
    public Task SwitchingTheModeInTheSettings_TakesEffectAtOnceAndIsKept() => RunShellAsync((shell, provider) =>
    {
        var bar = shell.StatusBarWindow!;
        var edge = shell.Edge!;
        Assert.True(bar.IsVisible);
        Assert.False(edge.Strip.IsVisible);

        provider.GetRequiredService<OverlayCommands>().OpenSettings();
        Headless.Settle(shell.SettingsWindow);
        var viewModel = (SettingsViewModel)shell.SettingsWindow!.DataContext!;
        Assert.True(viewModel.UsesStatusBar);

        viewModel.UsesEdgeButton = true;
        Headless.Settle();
        Assert.False(bar.IsVisible);
        Assert.True(edge.Strip.IsVisible);
        Assert.False(viewModel.UsesStatusBar);

        // The button shows itself once, to say where it is.
        Assert.True(edge.Button.IsVisible);
        _clock.Pass(EdgeHover.PeekDuration);
        Assert.False(edge.Button.IsVisible);
        Assert.Contains("\"StatusDisplay\": \"EdgeButton\"", File.ReadAllText(_folder.Combine("settings.json")), StringComparison.Ordinal);

        viewModel.UsesStatusBar = true;
        Headless.Settle();
        Assert.True(bar.IsVisible);
        Assert.False(edge.Strip.IsVisible);
        Assert.False(edge.Button.IsVisible);
        shell.SettingsWindow.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnEditedSettingsFile_SwitchesTheModeToo() => RunShellAsync(async (shell, provider) =>
    {
        var settings = provider.GetRequiredService<SettingsService>();
        File.WriteAllText(settings.FilePath, "{ \"StatusDisplay\": \"EdgeButton\" }");
        settings.ReloadIfChanged();

        await UntilAsync(() => shell.Edge!.Strip.IsVisible);
        Assert.False(shell.StatusBarWindow!.IsVisible);
    });

    [Fact]
    public Task RestingOnTheButton_OpensThePanelAndClosingItWatchesTheEdgeAgain() => RunEdgeShellAsync((shell, provider) =>
    {
        var state = provider.GetRequiredService<OverlayState>();
        var edge = shell.Edge!;
        Assert.False(shell.StatusBarWindow!.IsVisible);
        Assert.True(edge.Strip.IsVisible);
        Assert.False(edge.Button.IsVisible);
        Assert.Contains((edge.Strip, OverlayWindowKind.StatusBar), _windows.Configured);
        Assert.False(edge.Strip.ShowActivated);
        Assert.False(edge.Strip.ShowInTaskbar);
        Assert.True(edge.Strip.Topmost);
        _clock.Pass(EdgeHover.SettleTime);

        PointAt(edge.Strip, new Avalonia.Point(1, 100));
        Assert.False(edge.Button.IsVisible);
        _clock.Pass(EdgeHover.ShowDelay);
        Assert.True(edge.Button.IsVisible);
        Assert.False(edge.Button.ShowActivated);
        Assert.False(edge.Button.ShowInTaskbar);
        Assert.False(state.IsPanelOpen);

        PointAt(edge.Button, new Avalonia.Point(20, 20));
        _clock.Pass(EdgeHover.OpenDelay);
        Assert.True(state.IsPanelOpen);
        Assert.True(shell.PanelWindow!.IsVisible);
        Assert.False(edge.Button.IsVisible);
        Assert.False(edge.Strip.IsVisible);

        shell.Execute(RemoteCommand.TogglePanel);
        Headless.Settle();
        Assert.False(state.IsPanelOpen);
        Assert.True(edge.Strip.IsVisible);
        Assert.False(shell.StatusBarWindow.IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AClickOnTheButton_OpensThePanelAtOnceButOneOnTheStripDoesNot() => RunEdgeShellAsync((shell, provider) =>
    {
        var state = provider.GetRequiredService<OverlayState>();
        var edge = shell.Edge!;
        _clock.Pass(EdgeHover.SettleTime);
        PointAt(edge.Strip, new Avalonia.Point(1, 100));
        _clock.Pass(EdgeHover.ShowDelay);

        edge.Strip.MouseDown(new Avalonia.Point(1, 100), MouseButton.Left);
        edge.Strip.MouseUp(new Avalonia.Point(1, 100), MouseButton.Left);
        Headless.Settle();
        Assert.False(state.IsPanelOpen);

        PointAt(edge.Button, new Avalonia.Point(20, 20));
        edge.Button.MouseDown(new Avalonia.Point(20, 20), MouseButton.Left);
        edge.Button.MouseUp(new Avalonia.Point(20, 20), MouseButton.Left);
        Headless.Settle();
        Assert.True(state.IsPanelOpen);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ShowOrHideMeerkat_TakesTheWatchedEdgeAway() => RunEdgeShellAsync((shell, provider) =>
    {
        var state = provider.GetRequiredService<OverlayState>();
        var edge = shell.Edge!;

        shell.Execute(RemoteCommand.ToggleVisibility);
        Headless.Settle();
        Assert.False(state.IsVisible);
        Assert.False(edge.Strip.IsVisible);
        Assert.False(edge.Button.IsVisible);

        // The panel can still be asked for, and leaves nothing behind.
        shell.Execute(RemoteCommand.TogglePanel);
        shell.Execute(RemoteCommand.TogglePanel);
        Headless.Settle();
        Assert.False(edge.Strip.IsVisible);
        Assert.False(shell.StatusBarWindow!.IsVisible);

        shell.Execute(RemoteCommand.ToggleVisibility);
        Headless.Settle();
        Assert.True(edge.Strip.IsVisible);
        Assert.True(edge.Button.IsVisible);
        Assert.False(shell.StatusBarWindow.IsVisible);

        shell.Execute(RemoteCommand.Quit);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithTheEdgeButton_NewAlertsAreAnnouncedAndMarkTheButton() => RunEdgeShellAsync((shell, provider) =>
    {
        var edge = shell.Edge!;
        var dot = edge.Button.FindControl<Ellipse>("Dot")!;
        var broken = new WidgetAlert(WidgetSeverity.Error, "It broke", "badly", DateTimeOffset.Now);

        _widget.Report(WidgetSeverity.Error, broken);
        Headless.Settle();
        Assert.Equal("It broke \u2013 badly", Assert.Single(_announced));
        Assert.Contains("error", dot.Classes);
        Assert.DoesNotContain("known", dot.Classes);

        _widget.Report(WidgetSeverity.Error, broken);
        Headless.Settle();
        Assert.Single(_announced);

        // Put away, it stays marked, but as known.
        provider.GetRequiredService<StatusBarViewModel>().DismissAllAlerts();
        Assert.Contains("error", dot.Classes);
        Assert.Contains("known", dot.Classes);

        _widget.Report(WidgetSeverity.Ok);
        Headless.Settle();
        Assert.DoesNotContain("error", dot.Classes);
        Assert.DoesNotContain("known", dot.Classes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithTheStatusBar_NothingIsAnnouncedBecauseItShowsACard() => RunShellAsync((shell, provider) =>
    {
        _widget.Report(WidgetSeverity.Error, new WidgetAlert(WidgetSeverity.Error, "It broke", "badly", DateTimeOffset.Now));
        Headless.Settle();

        Assert.Single(provider.GetRequiredService<StatusBarViewModel>().Alerts);
        Assert.Empty(_announced);
        return Task.CompletedTask;
    });

    private static void PointAt(Window window, Avalonia.Point point)
    {
        window.MouseMove(point);
        Headless.Settle(window);
    }

    private Task RunEdgeShellAsync(Func<OverlayShell, IServiceProvider, Task> test)
    {
        File.WriteAllText(_folder.Combine("settings.json"), "{ \"StatusDisplay\": \"EdgeButton\" }");
        return RunShellAsync(test);
    }

    [Fact]
    public Task WhatAWidgetReports_IsReadOnlyOnceSharingIsSwitchedOnAndPluginsActOnIt() => RunShellAsync(
        async (shell, provider) =>
        {
            var reports = provider.GetRequiredService<WidgetReports>();
            var unshared = Assert.Single(reports.All());
            Assert.False(unshared.IsShared);
            Assert.Empty(unshared.Reports);

            // The plugin without a widget was loaded by the shell.
            var apps = provider.GetRequiredService<MeerkatApps>();
            Assert.Equal(["\"Why?\" on reports"], apps.Describe("Meerkat.Plugins.LogHints"));

            provider.GetRequiredService<OverlayCommands>().OpenSettings();
            Headless.Settle(shell.SettingsWindow);
            var viewModel = Assert.IsType<SettingsViewModel>(shell.SettingsWindow!.DataContext);
            viewModel.SelectWidget("fake");
            Headless.Settle(shell.SettingsWindow);
            var box = shell.SettingsWindow.GetVisualDescendants().OfType<CheckBox>()
                .Single(candidate => candidate.IsEffectivelyVisible && Equals(candidate.Content, "Share with other widgets"));

            box.IsChecked = true;
            await UntilAsync(() => reports.All().Single().IsShared);

            Assert.Single(reports.All().Single().Reports);
            Assert.Equal(["fake"], provider.GetRequiredService<SettingsService>().Current.SharingWidgets);
            Assert.Equal("Why?", Assert.Single(apps.For(MeerkatApps.BuiltIn).Reports.ActionsFor("fake", "broken")).Label);
        },
        System.IO.Path.Combine(AppContext.BaseDirectory, "extensions"));

    [Fact]
    public Task ArrangingTheTabs_KeepsThePlaceOfAWidgetThatIsNotThere() => RunShellAsync((shell, provider) =>
    {
        var settings = provider.GetRequiredService<SettingsService>();
        settings.Current.WidgetOrder = ["fake", "of-a-plugin-that-is-not-there"];

        provider.GetRequiredService<PanelViewModel>().CommitOrder();

        Assert.Equal(["fake", "of-a-plugin-that-is-not-there"], settings.Current.WidgetOrder);
        return Task.CompletedTask;
    });

    private static async Task UntilAsync(Func<bool> isThere)
    {
        for (var attempt = 0; attempt < 500 && !isThere(); attempt++)
        {
            await Task.Delay(10);
            Headless.Settle();
        }

        Assert.True(isThere());
    }

    private Task RunShellAsync(Func<OverlayShell, IServiceProvider, Task> test, params string[] pluginDirectories) => Headless.RunAsync(async () =>
    {
        var services = CreateServices(pluginDirectories);
        services.RemoveAll<IOverlayWidget>();
        services.AddSingleton<IOverlayWidget>(_widget);
        await using var provider = services.BuildServiceProvider();
        var shell = provider.GetRequiredService<OverlayShell>();
        shell.EdgeClock = _clock.After;
        shell.Announce = _announced.Add;
        _desktop.Triggers["toggle-panel"] = "Meta+M";

        await shell.StartAsync();
        Headless.Settle(shell.StatusBarWindow);
        try
        {
            await test(shell, provider);
        }
        finally
        {
            if (!_isShutDown)
            {
                shell.Execute(RemoteCommand.Quit);
                await UntilAsync(() => _isShutDown);
            }
        }
    });

    private IServiceCollection CreateServices(params string[] pluginDirectories)
    {
        var errorLog = new ErrorLog(_folder.Combine("error.log"));
        var services = App.CreateServices(new AppHost(errorLog, new ApplicationRestart(), new RemoteCommandQueue()), () => _isShutDown = true);

        services.AddSingleton(_ => new SettingsService(_folder.Combine("settings.json")));
        services.AddSingleton<IWindowSystem>(_windows);
        services.AddSingleton(_ => new HotkeyService(_desktop, errorLog, action => Avalonia.Threading.Dispatcher.UIThread.Post(action)));
        services.AddSingleton<IAutostart>(new FakeAutostartSwitch());
        services.AddSingleton<IWidgetSecretStore>(new Meerkat.Tests.Git.InMemorySecretStore());
        services.AddSingleton(_ => new Meerkat.App.Plugins.PluginCatalog(pluginDirectories, errorLog));
        return services;
    }

    private sealed class FakeWidget : IOverlayWidget
    {
        private TextBlock? _view;

        public string Id => "fake";

        public string Title => "Fake";

        public string ReportsDescription => "What broke.";

        public IReadOnlyList<WidgetReport> Reports =>
        [
            new() { Id = "broken", Kind = "fake-broken", Title = "Broken", Severity = WidgetSeverity.Error, Read = _ => Task.FromResult("error: broken") },
        ];

        // Created on first use, on the UI thread.
        public Control View => _view ??= new TextBlock();

        public bool IsRunning { get; private set; }

        public int Pokes { get; private set; }

        public event EventHandler? StatusChanged;

        public WidgetStatus? Status { get; private set; }

        public IReadOnlyList<WidgetAlert> Alerts { get; private set; } = [];

        public IReadOnlyList<WidgetHotkey> Hotkeys => [new("poke", "Poke", "Ctrl+Alt+P", () => Pokes++)];

        public void Report(WidgetSeverity severity, params WidgetAlert[] alerts)
        {
            Status = new WidgetStatus("Fake", "1", severity);
            Alerts = alerts;
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            IsRunning = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            IsRunning = false;
            return Task.CompletedTask;
        }
    }
}

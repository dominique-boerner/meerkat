using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.App.Accounts;
using Meerkat.App.Actions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.App.Tray;
using Meerkat.App.Updates;
using Meerkat.Platform;
using Meerkat.Platform.Plugins;
using Meerkat.Platform.Remote;
using Meerkat.Ssh;

namespace Meerkat.App.Overlay;

public sealed class OverlayShell(
    SettingsService settings,
    OverlayState state,
    StatusBarViewModel statusBar,
    PanelViewModel panel,
    OverlayCommands commands,
    WidgetReports widgetReports,
    MeerkatApps apps,
    WidgetMachineActions machineActions,
    AccountRegistry accounts,
    IEnumerable<IOverlayWidget> widgets,
    IGlobalShortcuts shortcuts,
    TrayIconService tray,
    UpdateService updates,
    UpdateViewModel updateViewModel,
    ApplicationRestart applicationRestart,
    IAutostart autostart,
    MachineRegistry machines,
    ISshClient ssh,
    PluginCatalog plugins,
    IPluginListSource pluginList,
    IPluginListStore pluginListStore,
    PluginInstaller pluginInstaller,
    PluginListTokens pluginListTokens,
    PluginUpdateService pluginUpdates,
    IServiceProvider services,
    IScreenCaptureExclusion captureExclusion,
    IOverlayWindows overlayWindows,
    IMonitorNames monitorNames,
    IPointerPosition pointer,
    ISystemAnimations animations,
    IDesktopNotifications notifications,
    IAppPaths paths,
    ErrorLog errorLog,
    IMenuBarIcon? menuBarIcon = null)
{
    // The shortcuts of the shell. Those of a widget are named by their key in the settings, which holds a slash.
    private const string TogglePanelShortcut = "toggle-panel";
    private const string ToggleVisibilityShortcut = "toggle-visibility";
    private const string ActionSearchShortcut = "action-search";
    private const string ShellArea = "Meerkat";
    private const string ShellIcon = "\uE713";
    private const double MinimumOpacity = 0.2;

    private static readonly TimeSpan WidgetStopTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AgeRefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly Size FallbackBarSize = new(240, 30);

    private readonly List<HostedWidget> _hostedWidgets = [];
    private readonly CancellationTokenSource _lifetime = new();
    private readonly AlertNews _alertNews = new();

    private StatusBarWindow? _statusBarWindow;
    private PanelWindow? _panelWindow;
    private SettingsWindow? _settingsWindow;
    private ActionPaletteWindow? _paletteWindow;
    private DispatcherTimer? _ageTimer;
    private string? _hotkeyWarning;
    private WidgetAlert? _shortcutAlert;
    private WidgetAlert? _pluginAlert;
    private bool _isExiting;
    private Dictionary<string, Action> _shortcutHandlers = [];
    private int _shortcutsVersion;

    // The panel was opened by a click on the icon in the menu bar, and hangs below it until it is closed.
    private bool _panelBelowIcon;
    private Point? _panelGrab;
    private ScreenInfo? _panelMoveFrom;

    /// <summary>The action search while it is open: what the shell handed to it, for the tests of that.</summary>
    internal ActionPaletteViewModel? ActionSearch => _paletteWindow?.DataContext as ActionPaletteViewModel;

    /// <summary>The settings while their window is open, for the tests of what the shell opens them on.</summary>
    internal SettingsViewModel? SettingsOnShow => _settingsWindow?.DataContext as SettingsViewModel;

    public async Task StartAsync()
    {
        _statusBarWindow = new StatusBarWindow(overlayWindows, animations) { DataContext = statusBar };
        _statusBarWindow.BarMoved += (_, position) => SaveStatusBarPosition(position.X, position.Y);
        _statusBarWindow.WorkingAreaAt = point => GetScreens().FirstOrDefault(screen => screen.Bounds.Contains(point))?.WorkingArea;
        _statusBarWindow.Closing += (_, e) => KeepOpen(e, () => { });
        _panelWindow = new PanelWindow(overlayWindows, animations) { DataContext = panel };
        _panelWindow.Dismissed += (_, _) => SetPanelOpen(false);
        _panelWindow.Closing += (_, e) => KeepOpen(e, () => SetPanelOpen(false));
        _panelWindow.Collapsed += (_, _) => ShowStatusBarAgain();
        _panelWindow.SizeRequested += (_, size) => ResizePanel(size);
        _panelWindow.SizeCommitted += (_, _) => SavePanelSize();
        _panelWindow.MoveStarted += (_, cursor) => BeginPanelMove(cursor);
        _panelWindow.MoveRequested += (_, cursor) => MovePanel(cursor);
        _panelWindow.MoveCommitted += (_, _) => SavePanelMove();

        panel.CloseRequested += (_, _) => SetPanelOpen(false);

        // A page may need more room than the general width, or the whole screen: the panel follows the tab that is shown.
        panel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PanelViewModel.SelectedWidget) && state.IsPanelOpen)
            {
                PlacePanel();
            }
        };
        statusBar.PanelToggleRequested += (_, _) => TogglePanel();
        statusBar.SettingsRequested += (_, _) => OpenSettings();
        statusBar.PinToggleRequested += (_, _) => TogglePin();
        statusBar.WidgetRequested += (_, widgetId) =>
        {
            // What the shell itself reports is put right in the settings.
            if (widgetId == StatusBarViewModel.ShellId)
            {
                OpenSettings();
            }
            else
            {
                ShowWidget(widgetId);
            }
        };
        statusBar.ActionRequested += (_, card) => RunAlertAction(card);
        statusBar.SetHiddenAlerts(settings.Current.HiddenAlerts);
        statusBar.HiddenAlertsChanged += (_, _) => SaveHiddenAlerts();
        panel.SettingsRequested += (_, _) => OpenSettings();
        tray.ToggleVisibilityRequested += (_, _) => ToggleVisibility();
        tray.TogglePanelRequested += (_, _) => TogglePanel();
        tray.PanelRequestedFromIcon += (_, _) => TogglePanelBelowIcon();
        tray.SettingsRequested += (_, _) => OpenSettings();
        tray.ExitRequested += async (_, _) => await ExitAsync(restart: false);
        commands.SettingsRequested += (_, _) => OpenSettings();
        commands.MachinesRequested += (_, _) => OpenSettings(onMachines: true);

        // The field for an account asks for this where the keyring no longer holds the secret of the one that is chosen.
        accounts.ShowRequested += (_, accountId) => OpenSettings(accountId: accountId);
        commands.WidgetRequested += (_, widgetId) => ShowWidget(widgetId);
        updates.RestartRequested += async (_, _) => await ExitAsync(restart: true);
        updateViewModel.PropertyChanged += (_, _) => RefreshStatus();
        _statusBarWindow.Screens.Changed += OnScreensChanged;

        foreach (var widget in widgets)
        {
            RegisterWidget(widget);
        }

        // Plugins come after the built-in widgets and cannot take the id of one of them.
        foreach (var widget in plugins.CreateWidgets(services, _hostedWidgets.Select(hosted => hosted.Entry.Id)))
        {
            RegisterWidget(widget);
        }

        // Only what runs and works is asked for its actions for a machine.
        machineActions.Attach(() => _hostedWidgets
            .Where(hosted => hosted.IsActive && hosted.Entry.Failure is null)
            .Select(hosted => hosted.Widget));

        // An account that a widget chose through an option it describes is in use by that widget, which the page Accounts says.
        accounts.AddUses(() => _hostedWidgets
            .Where(hosted => hosted.IsActive && hosted.Entry.Failure is null)
            .SelectMany(hosted => (hosted.Widget.Settings?.Options ?? [])
                .OfType<WidgetAccountOption>()
                .Select(option => (hosted.Widget.Title, option.Get()))));

        // Only what runs and works is read.
        widgetReports.Attach(() => _hostedWidgets
            .Where(hosted => hosted.IsActive && hosted.Entry.Failure is null)
            .Select(hosted => new RunningWidget(hosted.Widget)));

        // After the widgets, so that what a plugin adds finds them, and before any of them starts.
        plugins.LoadExtensions(services);

        ReportPluginProblems();

        ApplyWidgetOrder(settings.Current.WidgetOrder);
        panel.OrderChanged += (_, _) => SaveWidgetOrder();
        shortcuts.Activated += OnShortcutActivated;

        ApplySettings();
        if (ShowsStatusBar)
        {
            _statusBarWindow.Reveal();
        }

        // The settings file may be edited by hand; what is saved there counts as much as a change in the window.
        settings.Reloaded += async (_, _) => await OnSettingsReloadedAsync();
        settings.Watch(reload => Dispatcher.UIThread.Post(reload));

        state.SetVisible(true);

        // Ages such as "4 min ago" move on even when no widget reports anything new.
        _ageTimer = new DispatcherTimer(AgeRefreshInterval, DispatcherPriority.Background, (_, _) => RefreshStatus());

        _ = updates.RunAsync(_lifetime.Token);

        // Asks nobody until the user switched on that plugins are kept up to date.
        _ = pluginUpdates.RunAsync(_lifetime.Token);
        await SyncWidgetsAsync();
        RefreshStatus();
    }

    private void RegisterWidget(IOverlayWidget widget)
    {
        try
        {
            var hosted = new HostedWidget(
                widget,
                new WidgetEntryViewModel(widget.Id, widget.Title, widget.Icon)
                {
                    MinimumWidth = () => widget.MinimumPanelWidth,
                    PrefersFullScreen = () => widget.PrefersFullScreen,
                },
                [.. widget.Hotkeys.Select(hotkey => new HostedHotkey($"{widget.Id}/{hotkey.Id}", hotkey))]);

            // Widgets may report from a background thread; everything the shell shows is updated on the UI thread.
            widget.StatusChanged += (_, _) => Dispatcher.UIThread.Post(RefreshStatus);
            _hostedWidgets.Add(hosted);
        }
        catch (Exception exception)
        {
            // Without id and title the widget can neither be shown nor configured, so it is skipped entirely.
            errorLog.Write($"Widget {widget.GetType().FullName} could not be registered", exception);
        }
    }

    /// <summary>Says that a plugin does not work, for as long as the user wants to see it; the settings tell which one and why.</summary>
    private void ReportPluginProblems() => _pluginAlert = ShellAlerts.ForPlugins(
        [.. plugins.Plugins.Where(plugin => plugin.Problems.Count > 0).Select(plugin => plugin.Name)],
        DateTimeOffset.Now);

    /// <summary>Starts widgets that are enabled and stops those that were disabled in the settings.</summary>
    private async Task SyncWidgetsAsync()
    {
        foreach (var hosted in _hostedWidgets)
        {
            var isEnabled = !settings.Current.DisabledWidgets.Contains(hosted.Entry.Id);
            if (isEnabled && !hosted.IsActive)
            {
                hosted.IsActive = true;
                panel.AddWidget(hosted.Entry);
                await StartWidgetAsync(hosted);
            }
            else if (!isEnabled && hosted.IsActive)
            {
                hosted.IsActive = false;
                await StopWidgetAsync(hosted);
                panel.RemoveWidget(hosted.Entry);
            }
        }

        // A widget that was just enabled is added at the end; it belongs where the user arranged it.
        var activeEntries = _hostedWidgets.Where(hosted => hosted.IsActive).Select(hosted => hosted.Entry).ToList();
        for (var index = 0; index < activeEntries.Count; index++)
        {
            panel.MoveWidget(activeEntries[index], index);
        }

        ApplyShortcuts();
        RefreshStatus();
    }

    private async Task StartWidgetAsync(HostedWidget hosted)
    {
        try
        {
            hosted.Entry.Failure = null;
            hosted.Entry.Content = hosted.Widget.View;
            hosted.Entry.HeaderContent = hosted.Widget.HeaderView;
            await hosted.Widget.StartAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            errorLog.Write($"Widget '{hosted.Entry.Id}' failed to start", exception);
            hosted.FailedSince = DateTimeOffset.Now;
            hosted.Entry.Content = null;
            hosted.Entry.HeaderContent = null;
            hosted.Entry.Failure = new WidgetFailureViewModel(
                $"{exception.GetType().Name}: {exception.Message}",
                new AsyncRelayCommand(() => RestartWidgetAsync(hosted)),
                new RelayCommand(OpenErrorLog));
        }
    }

    private async Task StopWidgetAsync(HostedWidget hosted)
    {
        try
        {
            // A widget that hangs while stopping must not block the shell.
            await hosted.Widget.StopAsync(CancellationToken.None).WaitAsync(WidgetStopTimeout);
        }
        catch (Exception exception)
        {
            errorLog.Write($"Widget '{hosted.Entry.Id}' failed to stop", exception);
        }
    }

    private async Task RestartWidgetAsync(HostedWidget hosted)
    {
        await StopWidgetAsync(hosted);
        await StartWidgetAsync(hosted);
        RefreshStatus();
    }

    /// <summary>Collects what every widget reports and distributes it to the status bar and the panel.</summary>
    private void RefreshStatus()
    {
        var reports = new List<WidgetSnapshot>();
        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive))
        {
            var report = GetReport(hosted);
            hosted.Entry.Badge = report.Alerts.Count == 0 ? WidgetSeverity.Ok : report.Alerts.Max(alert => alert.Severity);
            reports.Add(report);
        }

        reports.Add(new WidgetSnapshot(null, [.. new[] { _shortcutAlert, _pluginAlert }.OfType<WidgetAlert>()], WidgetId: StatusBarViewModel.ShellId));

        statusBar.Update(reports, DateTimeOffset.Now, state.PanelHotkeyText, updateViewModel.Notice);
        tray.SetBroken(statusBar.IsBroken);

        AnnounceNews();

        // The chips of the bar are the tabs of the panel the bar grows into.
        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive))
        {
            hosted.Entry.SetChips(statusBar.Chips.Where(chip => chip.WidgetId == hosted.Entry.Id));
        }

        // What a widget offers for a machine follows its state.
        machineActions.Refresh();

        // What a widget lets others read follows its state, and so does who may read it.
        widgetReports.Refresh();
    }

    // Where the system cannot tell what is new, the bar stays: nothing must go wrong without anybody hearing of it.
    private bool ShowsStatusBar => settings.Current.ShowStatusBar || !notifications.IsSupported;

    /// <summary>Without the status bar, what it would show as a new card is told by a notification.</summary>
    private void AnnounceNews()
    {
        // Hidden, the widgets rest, and what they said last is not looked at.
        if (!state.IsVisible || _isExiting)
        {
            return;
        }

        // Kept up with the bar as well, so that switching it off does not tell what was seen already.
        var news = _alertNews.Take(statusBar.DueCards, DateTimeOffset.Now);

        // An open panel shows it itself.
        if (news.Count > 0 && !ShowsStatusBar && !state.IsPanelOpen)
        {
            Notify(news);
        }
    }

    private async void Notify(IReadOnlyList<AlertCardViewModel> news)
    {
        var (title, message) = AlertNews.Describe(news);
        try
        {
            await notifications.ShowAsync(title, message, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            // Meerkat is ending.
        }
        catch (Exception exception)
        {
            errorLog.Write("Showing a notification failed", exception);
        }
    }

    private WidgetSnapshot GetReport(HostedWidget hosted)
    {
        if (hosted.Entry.Failure is { } failure)
        {
            return new WidgetSnapshot(
                new WidgetStatus(hosted.Entry.Title, "–", WidgetSeverity.Error),
                [new WidgetAlert(WidgetSeverity.Error, $"{hosted.Entry.Title} widget was suspended", failure.Detail, hosted.FailedSince)],
                WidgetId: hosted.Entry.Id,
                Icon: hosted.Entry.Icon);
        }

        try
        {
            return new WidgetSnapshot(hosted.Widget.Status, hosted.Widget.Alerts, hosted.Widget.StatusCard, hosted.Entry.Id, hosted.Widget.AdditionalStatuses, hosted.Entry.Icon);
        }
        catch (Exception exception)
        {
            // A widget that cannot even report its status must not take the status bar down with it.
            errorLog.Write($"Widget '{hosted.Entry.Id}' failed to report its status", exception);
            return new WidgetSnapshot(null, []);
        }
    }

    private void OpenErrorLog()
    {
        try
        {
            Process.Start(new ProcessStartInfo(paths.ErrorLogFile) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            errorLog.Write("Opening the error log failed", exception);
        }
    }

    /// <summary>
    /// Does what a second start of Meerkat asked for. To be called on the UI thread, once the shell has started.
    /// </summary>
    /// <returns>The answer for whoever asked; null for a command that only does something.</returns>
    public string? Run(RemoteCommand command)
    {
        switch (command)
        {
            case RemoteCommand.TogglePanel:
                TogglePanel();
                return null;
            case RemoteCommand.Search:
                OpenActionSearch();
                return null;
            case RemoteCommand.ToggleVisibility:
                ToggleVisibility();
                return null;
            case RemoteCommand.CaptureNote:
            case RemoteCommand.CaptureTask:
                return InvokeRemoteHotkey(RemoteCommands.Get(command));
            case RemoteCommand.Quit:
                // Not awaited: whoever asked hears back before Meerkat is gone.
                Dispatcher.UIThread.Post(() => _ = ExitAsync(restart: false));
                return null;
            case RemoteCommand.Status:
                PixelRect? bar = _statusBarWindow is { } window && ShowsStatusBar
                    ? new PixelRect(window.Position, PixelSize.FromSize(window.ClientSize, window.DesktopScaling))
                    : null;
                return ShellStatus.Describe(
                    state.IsVisible,
                    state.IsPanelOpen,
                    _paletteWindow is not null,
                    _settingsWindow is not null,
                    bar,
                    _hostedWidgets.Count(hosted => hosted.IsActive),
                    [.. plugins.Plugins.Where(plugin => !plugin.IsDisabled && plugin.Problems.Count == 0).Select(plugin => plugin.Name)],
                    [.. plugins.Plugins.SelectMany(plugin => plugin.Problems.Select(problem => $"{plugin.Name}: {problem}"))]);
            default:
                return null;
        }
    }

    // Only running widgets answer, as with their hotkeys.
    private string? InvokeRemoteHotkey(RemoteCommandInfo command)
    {
        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive))
        {
            if (hosted.Hotkeys.FirstOrDefault(hotkey => hotkey.SettingsKey == command.WidgetHotkey) is { } hotkey)
            {
                InvokeWidgetHotkey(hosted, hotkey);
                return null;
            }
        }

        return $"{command.Title}: the widget that does this is switched off.\n";
    }

    private void TogglePanel() => SetPanelOpen(!state.IsPanelOpen);

    private void TogglePanelBelowIcon() => SetPanelOpen(!state.IsPanelOpen, belowIcon: true);

    /// <summary>Opens the search for what the widgets offer to do, above whatever the user works in.</summary>
    private void OpenActionSearch()
    {
        if (_paletteWindow is not null)
        {
            _paletteWindow.Activate();
            return;
        }

        ShowActionSearch();
    }

    private ActionPaletteViewModel ShowActionSearch()
    {
        var viewModel = new ActionPaletteViewModel(CollectActions(), [.. settings.Current.RecentActions]);
        viewModel.ActionUsed += (_, key) => RememberAction(key);
        viewModel.WidgetRequested += (_, widgetId) => ShowWidget(widgetId);
        _paletteWindow = new ActionPaletteWindow(viewModel, overlayWindows);
        _paletteWindow.Closed += (_, _) => _paletteWindow = null;
        // Called up by a key, so it appears where the user looks, which need not be the monitor of Meerkat.
        var at = pointer.Current is { } position ? new PixelPoint(position.X, position.Y) : (PixelPoint?)null;
        _paletteWindow.Open(MonitorLocator.At(GetScreens(), at, settings.Current.Monitor));
        return viewModel;
    }

    /// <summary>
    /// Does what the button of a card offers. The action search does it, begun at the action, so that a
    /// card asks and answers exactly as the search would. An action the widget no longer offers leads to
    /// the page of the widget instead, where the user sees why.
    /// </summary>
    private void RunAlertAction(AlertCardViewModel card)
    {
        if (card.Action is not { } action)
        {
            return;
        }

        // A search that is open belongs to something else the user was about to do.
        _paletteWindow?.Close();

        // Begun only once the window listens, as an action may be over before it returns.
        if (!ShowActionSearch().Start(card.WidgetId, action.ActionId, action.TargetId))
        {
            _paletteWindow?.Close();
            ShowWidget(card.WidgetId);
        }
    }

    private List<PaletteAction> CollectActions()
    {
        var actions = new List<PaletteAction>();
        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive && hosted.Entry.Failure is null))
        {
            try
            {
                actions.AddRange(hosted.Widget.Actions.Select(action => new PaletteAction(hosted.Entry.Id, hosted.Entry.Title, hosted.Entry.Icon, action)));
            }
            catch (Exception exception)
            {
                // A widget that cannot say what it offers must not keep the others from being found.
                errorLog.Write($"Widget '{hosted.Entry.Id}' failed to list its actions", exception);
            }
        }

        actions.AddRange(CreateShellActions().Select(action => new PaletteAction(null, ShellArea, ShellIcon, action)));
        return actions;
    }

    private IEnumerable<WidgetAction> CreateShellActions()
    {
        yield return new WidgetAction
        {
            Id = "open-panel",
            Title = "Open panel",
            Hint = state.PanelHotkeyText,
            Run = (_, _) =>
            {
                SetPanelOpen(true);
                return Task.FromResult(WidgetActionResult.Done);
            },
        };
        yield return new WidgetAction
        {
            Id = "toggle-visibility",
            Title = state.IsVisible ? "Hide status display" : "Show status display",
            Hint = ShortcutGesture.ToDisplayText(settings.Current.ToggleVisibilityHotkey),
            Run = (_, _) =>
            {
                ToggleVisibility();
                return Task.FromResult(WidgetActionResult.Done);
            },
        };
        if (statusBar.Alerts.Count > 0)
        {
            yield return new WidgetAction
            {
                Id = "dismiss-cards",
                Title = "Put all cards away",
                Hint = statusBar.Alerts.Count == 1 ? "1 card" : $"{statusBar.Alerts.Count} cards",
                Run = (_, _) =>
                {
                    var count = statusBar.DismissAllAlerts();
                    return Task.FromResult(WidgetActionResult.Success(count == 1 ? "1 card was put away" : $"{count} cards were put away"));
                },
            };
        }

        yield return new WidgetAction
        {
            Id = "open-settings",
            Title = "Open settings",
            Run = (_, _) =>
            {
                OpenSettings();
                return Task.FromResult(WidgetActionResult.Done);
            },
        };
    }

    private void RememberAction(string key)
    {
        var recent = settings.Current.RecentActions;
        recent.Remove(key);
        recent.Insert(0, key);
        if (recent.Count > ActionPaletteViewModel.MaxRecent)
        {
            recent.RemoveRange(ActionPaletteViewModel.MaxRecent, recent.Count - ActionPaletteViewModel.MaxRecent);
        }

        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Remembering the last action failed", exception);
        }
    }

    /// <summary>Opens the panel on the page of a widget; without an id the panel opens where it was left.</summary>
    private void ShowWidget(string? widgetId)
    {
        if (_hostedWidgets.FirstOrDefault(hosted => hosted.IsActive && hosted.Entry.Id == widgetId) is { } hosted)
        {
            panel.SelectCommand.Execute(hosted.Entry);
        }

        SetPanelOpen(true);
    }

    /// <param name="belowIcon">The panel opens below the icon in the menu bar, as it was clicked.</param>
    private void SetPanelOpen(bool isOpen, bool animated = true, bool belowIcon = false)
    {
        if (_panelWindow is null || state.IsPanelOpen == isOpen)
        {
            return;
        }

        // The state is set first: hiding the window deactivates it, which would otherwise ask to close it again.
        state.SetPanelOpen(isOpen);
        if (isOpen)
        {
            _panelBelowIcon = belowIcon;
            PlacePanel();
            _panelWindow.Open();

            // The panel begins as the bar, where the bar is. The bar goes once the panel is drawn, so that
            // there is no moment without either.
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (state.IsPanelOpen)
                    {
                        _statusBarWindow?.Conceal();
                    }
                },
                DispatcherPriority.Background);
        }
        else
        {
            _panelWindow.Dismiss(animated);
        }
    }

    /// <summary>The panel has shrunk back into the bar, which takes over from it.</summary>
    private void ShowStatusBarAgain()
    {
        if (ShowsStatusBar && state.IsVisible && !state.IsPanelOpen && !_isExiting)
        {
            _statusBarWindow?.Reveal();
        }
    }

    /// <summary>What the widget on show needs as the width of the panel; a widget that fails at it needs nothing.</summary>
    private double? NeededPanelWidth()
    {
        try
        {
            return panel.SelectedWidget?.MinimumWidth?.Invoke();
        }
        catch (Exception exception)
        {
            errorLog.Write($"Widget '{panel.SelectedWidget?.Id}' failed to tell the width it needs", exception);
            return null;
        }
    }

    private double WantedPanelWidth() => PanelPlacement.WantedWidth(settings.Current.EffectivePanelWidth, NeededPanelWidth());

    /// <summary>Whether the page on show fills the screen: as the user chose for its widget, or else as the widget prefers.</summary>
    private bool ShowsFullScreen() =>
        panel.SelectedWidget is { } selected
        && (settings.Current.WidgetFullScreen.TryGetValue(selected.Id, out var chosen) ? chosen : PrefersFullScreen(selected));

    /// <summary>What a widget prefers for its page; one that fails to say gets the size of the others.</summary>
    private bool PrefersFullScreen(WidgetEntryViewModel entry)
    {
        try
        {
            return entry.PrefersFullScreen?.Invoke() ?? false;
        }
        catch (Exception exception)
        {
            errorLog.Write($"Widget '{entry.Id}' failed to tell whether it prefers full screen", exception);
            return false;
        }
    }

    private EdgeGap Gap => EdgeGap.For(settings.Current.KeepDistanceFromScreenEdges);

    private void ResizePanel(Size? size)
    {
        // On a page that needs more room than the others the drag began at that width, not at the general one.
        settings.Current.PanelWidth = size is { } dragged
            ? PanelPlacement.GeneralWidthAfterDrag(settings.Current.EffectivePanelWidth, NeededPanelWidth(), dragged.Width)
            : OverlaySettings.DefaultPanelWidth;
        settings.Current.PanelHeight = PanelPlacement.HeightAfterDrag(
            settings.Current.PanelFullHeight,
            settings.Current.PanelHeight,
            size?.Height,
            OverlaySettings.DefaultPanelHeight);
        PlacePanel();
    }

    private void SavePanelSize()
    {
        // Keep what is stored within the limits that were applied while dragging.
        settings.Current.PanelWidth = settings.Current.EffectivePanelWidth;
        settings.Current.PanelHeight = settings.Current.EffectivePanelHeight;
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving the panel size failed", exception);
        }
    }

    /// <summary>Arranges the widgets as listed; those not listed keep their relative order behind the others.</summary>
    private void ApplyWidgetOrder(IReadOnlyList<string> order)
    {
        var position = order.Select((id, index) => (id, index)).ToDictionary(entry => entry.id, entry => entry.index);

        // OrderBy is stable, which keeps the built-in order for widgets the user never moved.
        var ordered = _hostedWidgets.OrderBy(hosted => position.GetValueOrDefault(hosted.Entry.Id, int.MaxValue)).ToList();
        _hostedWidgets.Clear();
        _hostedWidgets.AddRange(ordered);
    }

    /// <summary>Takes over the order of the tabs in the panel; the chips in the status bar follow it.</summary>
    private void SaveWidgetOrder()
    {
        // Disabled widgets have no tab; they keep their place relative to each other behind the visible ones.
        ApplyWidgetOrder([.. panel.Widgets.Select(entry => entry.Id)]);
        settings.Current.WidgetOrder = AbsentWidgets.KeepOrder(settings.Current.WidgetOrder, _hostedWidgets.Select(hosted => hosted.Entry.Id));
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving the widget order failed", exception);
        }

        RefreshStatus();
    }

    private void SaveStatusBarPosition(double x, double y)
    {
        settings.Current.StatusBarX = x;
        settings.Current.StatusBarY = y;

        // The bar may have been dragged onto another monitor, which is then the one Meerkat appears on.
        var movedTo = MonitorLocator.DraggedTo(GetScreens(), _statusBarWindow?.WorkingArea, settings.Current.Monitor);
        if (movedTo is not null)
        {
            settings.Current.Monitor = movedTo.Name;
        }

        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving the status bar position failed", exception);
        }

        if (movedTo is null)
        {
            return;
        }

        // The panel and the action search follow the bar.
        ApplyBounds();
        ShowMonitorInOpenSettings(movedTo.Name);
    }

    // Settings that are open show the monitor Meerkat is on now, which they would otherwise write back
    // with the next change.
    private void ShowMonitorInOpenSettings(string? name)
    {
        if (_settingsWindow?.DataContext is SettingsViewModel openSettings
            && openSettings.Monitors.FirstOrDefault(option => option.DeviceName == name) is { } option)
        {
            openSettings.SelectedMonitor = option;
        }
    }

    /// <summary>
    /// The handle in the head of the panel was taken. The panel is where the bar is, so what is dragged
    /// is the bar, and the panel grows out of wherever that gets to: remembered is where in the bar the
    /// pointer would be, in units, which stays the same on a monitor that is scaled differently.
    /// </summary>
    internal void BeginPanelMove(PixelPoint cursor)
    {
        _panelGrab = null;
        if (_statusBarWindow is null || _panelWindow is not { CanBeMoved: true })
        {
            return;
        }

        var monitor = ResolveMonitor();
        var bar = ScreenGeometry.BarTopLeft(
            settings.Current.StatusBarX,
            settings.Current.StatusBarY,
            ScreenGeometry.ToUnits(monitor.WorkingArea, monitor.Scaling),
            BarSizeForPanel(),
            Gap);
        _panelGrab = InArea(cursor, monitor) - bar;
        _panelMoveFrom = monitor;
    }

    internal void MovePanel(PixelPoint cursor)
    {
        if (_panelGrab is not { } grab || _statusBarWindow is null)
        {
            return;
        }

        // Over the edge of its monitor Meerkat goes on to the one the pointer is on. A monitor the
        // system has no name for cannot be chosen, unless it is the primary one, which no name means.
        var monitor = ResolveMonitor();
        if (GetScreens().FirstOrDefault(screen => screen.Bounds.Contains(cursor)) is { } entered
            && entered != monitor
            && (entered.Name is not null || entered.IsPrimary))
        {
            monitor = entered;
            settings.Current.Monitor = entered.Name;
        }

        var (x, y) = StatusBarPlacement.FromBarPosition(
            InArea(cursor, monitor) - grab,
            ScreenGeometry.ToUnits(monitor.WorkingArea, monitor.Scaling),
            BarSizeForPanel(),
            Gap);
        settings.Current.StatusBarX = x;
        settings.Current.StatusBarY = y;
        _statusBarWindow.SetPosition(x, y);
        ApplyBounds();
    }

    internal void SavePanelMove()
    {
        if (_panelGrab is null)
        {
            return;
        }

        _panelGrab = null;
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving the status bar position failed", exception);
        }

        var monitor = ResolveMonitor();
        if (monitor != _panelMoveFrom)
        {
            ShowMonitorInOpenSettings(monitor.Name);
        }

        _panelMoveFrom = null;
    }

    // A point of the screen in units from the corner of the working area of a monitor, as the bar is placed.
    private static Point InArea(PixelPoint point, ScreenInfo monitor) =>
        new((point.X - monitor.WorkingArea.X) / monitor.Scaling, (point.Y - monitor.WorkingArea.Y) / monitor.Scaling);

    // A bar that was never shown has no size yet; the panel then grows out of one of the usual size.
    private Size BarSizeForPanel() => _statusBarWindow?.BarSize is { Width: > 0 } size ? size : FallbackBarSize;

    private void TogglePin()
    {
        var pinned = !settings.Current.AlwaysOnTop;

        // Settings that are open show the switch and write it: they are told, and do the rest. They
        // would otherwise put the old value back with the next change.
        if (_settingsWindow?.DataContext is SettingsViewModel openSettings)
        {
            openSettings.AlwaysOnTop = pinned;
            return;
        }

        settings.Current.AlwaysOnTop = pinned;
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving whether Meerkat stays in front failed", exception);
        }

        ApplySettings();
    }

    private void ToggleVisibility()
    {
        if (_statusBarWindow is null)
        {
            return;
        }

        if (state.IsVisible)
        {
            // Everything disappears at once; a panel still shrinking would look like a glitch. Hidden is
            // said first, so that the bar does not come back for the panel that closes.
            state.SetVisible(false);
            SetPanelOpen(false, animated: false);
            _statusBarWindow.Conceal();
        }
        else
        {
            state.SetVisible(true);

            // While the panel is open it stands in for the bar, which returns when the panel closes.
            if (!state.IsPanelOpen && ShowsStatusBar)
            {
                _statusBarWindow.Reveal();
            }
        }
    }

    private void SaveSettingsSize(double width, double height)
    {
        settings.Current.SettingsWidth = width;
        settings.Current.SettingsHeight = height;
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving the size of the settings window failed", exception);
        }
    }

    private void OpenSettings(bool onMachines = false, string? accountId = null)
    {
        // Asked for from the panel, the settings open where the user is: on the page of the widget shown there.
        var widgetId = state.IsPanelOpen && !onMachines && accountId is null ? panel.SelectedWidget?.Id : null;
        if (_settingsWindow is null)
        {
            var window = new SettingsWindow { IsAnimated = animations.AreEnabled, DataContext = CreateSettingsViewModel() };
            window.Restore(settings.Current.EffectiveSettingsWidth, settings.Current.EffectiveSettingsHeight);
            window.SizeCommitted += (_, _) => SaveSettingsSize(window.Width, window.Height);
            _settingsWindow = window;
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        if (_settingsWindow.DataContext is SettingsViewModel viewModel)
        {
            if (onMachines)
            {
                viewModel.SelectMachines();
            }
            else if (accountId is not null)
            {
                viewModel.SelectAccount(accountId);
            }
            else if (widgetId is not null)
            {
                viewModel.SelectWidget(widgetId);
            }
        }

        _settingsWindow.Activate();
    }

    private SettingsViewModel CreateSettingsViewModel()
    {
        // A widget belongs to the plugin whose assembly holds it.
        var pluginNames = new HashSet<string>(plugins.Plugins.Select(plugin => plugin.Name), StringComparer.OrdinalIgnoreCase);

        var registry = new PluginRegistryViewModel(
            pluginList,
            pluginNames,
            PluginDescription.CurrentPlatform,
            PluginContract.Offered[PluginContract.WidgetAssemblyName].Major,
            commands.OpenUrl,
            pluginListStore,
            versionOf: name => plugins.Plugins.FirstOrDefault(plugin => string.Equals(plugin.Name, name, StringComparison.OrdinalIgnoreCase))?.Version,
            installer: pluginInstaller,
            choice: PluginListChoice.Of(settings.Current),
            choose: ChoosePluginLists,
            tokens: pluginListTokens,
            isHeld: pluginUpdates.IsHeld);
        SettingsViewModel? viewModel = null;
        PluginViewModel Describe(PluginInfo plugin)
        {
            var widget = _hostedWidgets.FirstOrDefault(hosted => string.Equals(PluginOf(hosted), plugin.Name, StringComparison.OrdinalIgnoreCase));
            // Read from the folder each time the settings open: it is what is installed now, by the rules of this Meerkat.
            return new PluginViewModel(plugin, apps.Describe(plugin.Name), registry.Find(plugin.Name), PluginFindings.ReadFolder(plugin.Directory, plugin.Name))
            {
                Icon = widget is { Widget.Icon.Length: > 0 } ? widget.Widget.Icon : PluginViewModel.DefaultIcon,
                ShowSettings = widget is null ? null : () => viewModel?.SelectWidget(widget.Entry.Id),
                OpenFolder = OpenFolder,
                OpenUrl = commands.OpenUrl,
                ShowLog = OpenErrorLog,
                SetEnabled = enabled => NotePlugin(settings.Current.DisabledPlugins, plugin.Name, !enabled),

                // Only what the user installed is the user's to remove.
                SetRemoval = IsInFolder(plugin.Directory, paths.UserPluginDirectory)
                    ? pending => NotePlugin(settings.Current.PluginsToRemove, plugin.Name, pending)
                    : null,
                IsRemovalPending = settings.Current.PluginsToRemove.Contains(plugin.Name, StringComparer.OrdinalIgnoreCase),
            };
        }

        List<PluginViewModel> described = [.. plugins.Plugins.Select(Describe)];
        WidgetPageViewModel Page(HostedWidget hosted)
        {
            var plugin = PluginOf(hosted) is { } name
                ? described.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
                : null;
            var (view, description) = CreateSettingsView(hosted);
            var prefersFullScreen = PrefersFullScreen(hosted.Entry);
            return new WidgetPageViewModel(
                hosted.Entry.Id,
                hosted.Entry.Title,
                !settings.Current.DisabledWidgets.Contains(hosted.Entry.Id),
                view)
            {
                IsFromPlugin = PluginOf(hosted) is not null,
                Plugin = plugin,
                PrefersFullScreen = prefersFullScreen,
                IsFullScreen = settings.Current.WidgetFullScreen.TryGetValue(hosted.Entry.Id, out var chosen) ? chosen : prefersFullScreen,

                // The widget says what its page is for. One that does not is spoken for by its plugin, or by the shell if it is one of Meerkat.
                Subtitle = description ?? plugin?.Summary,
            };
        }

        viewModel = new SettingsViewModel(
            settings,
            MonitorLocator.GetOptions(GetScreens()),
            [.. _hostedWidgets.Select(Page)],
            updateViewModel,
            new MachinesPageViewModel(machines, ssh, SshConfigFile.ReadHostAliases(SshConfigFile.DefaultPath)),
            [.. _hostedWidgets.SelectMany(hosted => hosted.Hotkeys.Select(hotkey => new WidgetHotkeyViewModel(
                hotkey.SettingsKey,
                hotkey.Definition.Title,
                hosted.Entry.Title,
                ShortcutGesture.Normalize(GetGestureText(hotkey)),
                hosted.Entry.Id)))],
            autostart,
            _hotkeyWarning,
            described,
            captureExclusion.IsSupported,
            shortcuts.Assignment,
            notifications.IsSupported,
            new AccountsPageViewModel(accounts))
        {
            SuspendHotkeys = shortcuts.Suspend,
            OpenSettingsFile = OpenSettingsFile,
            OpenPluginsFolder = OpenPluginsFolder,
            OpenUrl = commands.OpenUrl,
            OpenLog = OpenErrorLog,
            Registry = registry,
            RestartApplication = () => _ = ExitAsync(restart: true),
        };
        viewModel.Applied += async (_, _) =>
        {
            ApplySettings();
            await SyncWidgetsAsync();
        };
        viewModel.UpdateSettingsApplied += async (_, _) =>
        {
            updateViewModel.Refresh();
            if (settings.Current.Updates.CheckAutomatically)
            {
                await updates.CheckAsync(userInitiated: false);
            }
        };
        return viewModel;
    }

    /// <summary>The plugin a widget comes from: the one whose assembly holds it. Null for a widget of Meerkat.</summary>
    private string? PluginOf(HostedWidget hosted) =>
        hosted.Widget.GetType().Assembly.GetName().Name is { } assembly
        && plugins.Plugins.Any(plugin => string.Equals(plugin.Name, assembly, StringComparison.OrdinalIgnoreCase))
            ? assembly
            : null;

    private (Control? View, string? Description) CreateSettingsView(HostedWidget hosted)
    {
        try
        {
            // The field says whom an account is given to: the plugin the widget comes from, and nobody for a widget of Meerkat.
            return WidgetSettingsPages.Create(hosted.Widget, apps.For(PluginOf(hosted) ?? MeerkatApps.BuiltIn).Accounts, commands.OpenUrl);
        }
        catch (Exception exception)
        {
            // What a plugin hands over is not to keep the settings from opening.
            errorLog.Write($"Widget '{hosted.Entry.Id}' failed to create its settings page", exception);
            return (null, null);
        }
    }

    private void OpenSettingsFile()
    {
        try
        {
            // Somebody who never changed a setting has no file yet; it is written so that there is one to open.
            settings.Save();
            Process.Start(new ProcessStartInfo(settings.FilePath) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            errorLog.Write("Opening the settings file failed", exception);
        }
    }

    private static bool IsInFolder(string directory, string folder) =>
        string.Equals(
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory))),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Puts the name of a plugin on a list of the settings or takes it off, and stores that.</summary>
    private void ChoosePluginLists(PluginListChoice choice)
    {
        settings.Current.UsePublicPluginList = choice.UsePublic;
        settings.Current.PluginLists = [.. choice.Further];
        settings.Current.PluginListsOff = [.. choice.Off ?? []];
        settings.Current.KeepPluginsUpToDate = choice.KeepUpToDate;
        settings.Current.PluginListsKeptUpToDate = [.. choice.KeptUpToDate];
        try
        {
            settings.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            errorLog.Write("Which lists of plugins are read could not be stored", exception);
        }
    }

    private void NotePlugin(List<string> names, string name, bool listed)
    {
        names.RemoveAll(known => string.Equals(known, name, StringComparison.OrdinalIgnoreCase));
        if (listed)
        {
            names.Add(name);
        }

        try
        {
            settings.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            errorLog.Write($"What was chosen for plugin '{name}' could not be stored", exception);
        }
    }

    private void OpenFolder(string directory)
    {
        try
        {
            Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            errorLog.Write("Opening the folder of a plugin failed", exception);
        }
    }

    private void OpenPluginsFolder()
    {
        try
        {
            // Nobody has the folder before the first plugin; it is created so that there is a place to put one.
            Directory.CreateDirectory(paths.UserPluginDirectory);
            Process.Start(new ProcessStartInfo(paths.UserPluginDirectory) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            errorLog.Write("Opening the plugins folder failed", exception);
        }
    }

    private void SaveHiddenAlerts()
    {
        settings.Current.HiddenAlerts = new Dictionary<string, DateTimeOffset?>(statusBar.HiddenAlerts);
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Remembering the cards that were put away failed", exception);
        }
    }

    /// <summary>Follows settings that were changed in the file instead of in the window.</summary>
    private async Task OnSettingsReloadedAsync()
    {
        ApplyWidgetOrder(settings.Current.WidgetOrder);
        statusBar.SetHiddenAlerts(settings.Current.HiddenAlerts);
        ApplySettings();
        await SyncWidgetsAsync();
        updateViewModel.Refresh();

        // What the window shows was read from the old settings.
        if (_settingsWindow is { DataContext: SettingsViewModel shown })
        {
            var selected = shown.SelectedWidget?.Id;
            var viewModel = CreateSettingsViewModel();
            if (selected is not null)
            {
                viewModel.SelectWidget(selected);
            }

            _settingsWindow.DataContext = viewModel;
        }
    }

    private void ApplySettings()
    {
        if (_statusBarWindow is null)
        {
            return;
        }

        var current = settings.Current;
        captureExclusion.SetEnabled(current.HideFromScreenCapture);
        _statusBarWindow.BarOpacity = Math.Clamp(current.Opacity, MinimumOpacity, 1.0);
        statusBar.AlwaysShowAllSources = current.AlwaysShowAllSources;
        statusBar.IsPinned = current.AlwaysOnTop;
        _statusBarWindow.Topmost = current.AlwaysOnTop;
        ApplyLook();
        if (_panelWindow is not null)
        {
            _panelWindow.Topmost = current.AlwaysOnTop;
            _panelWindow.BarOpacity = _statusBarWindow.BarOpacity;
        }

        _statusBarWindow.SetGap(Gap);
        _statusBarWindow.SetPosition(current.StatusBarX, current.StatusBarY);
        ApplyBounds();
        ApplyStatusBarChoice();

        ApplyShortcuts();
        RefreshStatus();
    }

    // One look for all of Meerkat: every window takes it from the application.
    private void ApplyLook()
    {
        if (Application.Current is { } application)
        {
            application.RequestedThemeVariant = Looks.Variant(settings.Current.Look);
        }
    }

    // The setting may be changed while Meerkat runs. The window stays either way: it knows the monitors,
    // and the panel grows out of the place it has.
    private void ApplyStatusBarChoice()
    {
        if (!ShowsStatusBar)
        {
            _statusBarWindow?.Conceal();
        }
        else if (_statusBarWindow is { IsVisible: false } && _panelWindow is not { IsVisible: true })
        {
            // A panel that is still there brings the bar back itself once it has shrunk into it.
            ShowStatusBarAgain();
        }
    }

    // The system is handed all shortcuts at once and says what came of each, which may take a while
    // where it asks the user first.
    private async void ApplyShortcuts()
    {
        var current = settings.Current;
        var version = ++_shortcutsVersion;
        var wanted = new List<GlobalShortcut>();
        var handlers = new Dictionary<string, Action>();
        var failed = new List<string>();

        void Add(string id, string description, string text, Action handler)
        {
            if (ShortcutGesture.TryParse(text, out var gesture))
            {
                wanted.Add(new GlobalShortcut(id, description, gesture));
                handlers[id] = handler;
            }
            else
            {
                failed.Add(text);
            }
        }

        Add(TogglePanelShortcut, "Open or close the panel", current.TogglePanelHotkey, TogglePanel);
        Add(ToggleVisibilityShortcut, "Show or hide Meerkat", current.ToggleVisibilityHotkey, ToggleVisibility);
        Add(ActionSearchShortcut, "Search the actions", current.ActionSearchHotkey, OpenActionSearch);

        // Every widget that is switched on, whether it runs yet or not. At the start the shortcuts are set
        // before the widgets run and again afterwards, and a desktop that keeps the user's choices, such as
        // KDE Plasma, forgets those that one call leaves out and asks about them again with the next.
        foreach (var hosted in _hostedWidgets.Where(hosted => !current.DisabledWidgets.Contains(hosted.Entry.Id)))
        {
            foreach (var hotkey in hosted.Hotkeys)
            {
                Add(hotkey.SettingsKey, hotkey.Definition.Title, GetGestureText(hotkey), () =>
                {
                    // Only running widgets answer their hotkeys.
                    if (hosted.IsActive)
                    {
                        InvokeWidgetHotkey(hosted, hotkey);
                    }
                });
            }
        }

        _shortcutHandlers = handlers;
        IReadOnlyList<ShortcutBinding> bindings;
        try
        {
            bindings = await shortcuts.BindAsync(wanted, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            errorLog.Write("The shortcuts could not be set", exception);
            bindings = [];
        }

        // Asked again in the meantime; the later answer is the one that counts.
        if (version != _shortcutsVersion)
        {
            return;
        }

        var bound = bindings.ToDictionary(binding => binding.Id, binding => binding.Gesture);
        failed.AddRange(wanted
            .Where(shortcut => bound.GetValueOrDefault(shortcut.Id) is null)
            .Select(shortcut => shortcut.PreferredGesture.ToDisplayText()));

        // What the system bound is what the user has to press, even where it differs from what was asked for.
        string TextOf(string id, string text) =>
            bound.GetValueOrDefault(id)?.ToDisplayText() ?? ShortcutGesture.ToDisplayText(text);

        state.SetHotkeyTexts(
            TextOf(TogglePanelShortcut, current.TogglePanelHotkey),
            TextOf(ToggleVisibilityShortcut, current.ToggleVisibilityHotkey));

        var warning = ShortcutTexts.Warning(failed, shortcuts.Assignment);

        // Shortcuts are applied on several occasions; the card keeps its age for as long as it says the same.
        if (warning != _hotkeyWarning)
        {
            _shortcutAlert = ShellAlerts.ForShortcuts(failed, DateTimeOffset.Now, shortcuts.Assignment);
            RefreshStatus();
        }

        _hotkeyWarning = warning;
        if (_settingsWindow?.DataContext is SettingsViewModel openSettings)
        {
            openSettings.HotkeyWarning = warning;
        }
    }

    private void OnShortcutActivated(object? sender, ShortcutActivatedEventArgs e)
    {
        void Run()
        {
            if (_shortcutHandlers.TryGetValue(e.Id, out var handler))
            {
                handler();
            }
        }

        // The system may tell from a thread of its own; everything the shell does happens on the UI thread.
        if (Dispatcher.UIThread.CheckAccess())
        {
            Run();
        }
        else
        {
            Dispatcher.UIThread.Post(Run);
        }
    }

    private string GetGestureText(HostedHotkey hotkey) =>
        settings.Current.WidgetHotkeys.GetValueOrDefault(hotkey.SettingsKey, hotkey.Definition.DefaultGesture);

    private void InvokeWidgetHotkey(HostedWidget hosted, HostedHotkey hotkey)
    {
        try
        {
            hotkey.Definition.Handler();
        }
        catch (Exception exception)
        {
            errorLog.Write($"Hotkey '{hotkey.SettingsKey}' of widget '{hosted.Entry.Id}' failed", exception);
        }
    }

    private void ApplyBounds()
    {
        if (_statusBarWindow is null || _isExiting)
        {
            return;
        }

        _statusBarWindow.SetWorkingArea(ResolveMonitor().WorkingArea);
        if (state.IsPanelOpen)
        {
            PlacePanel();
        }
    }

    private IReadOnlyList<ScreenInfo> GetScreens() => _statusBarWindow is { } window ? MonitorLocator.From(window.Screens, monitorNames) : [];

    private ScreenInfo ResolveMonitor() => MonitorLocator.Resolve(GetScreens(), settings.Current.Monitor);

    /// <summary>Tells the panel where the bar is that it grows out of, and how large it may get from there.</summary>
    private void PlacePanel()
    {
        if (_panelWindow is null || _statusBarWindow is null)
        {
            return;
        }

        var current = settings.Current;
        var fullScreen = ShowsFullScreen();
        var gap = Gap;
        PanelPlacement Sized(PanelPlacement chosen) => current.PanelFullHeight ? chosen.OverFullHeight(gap) : chosen;

        // Below the icon in the menu bar where it was clicked, and also where no bar is shown to grow out of.
        if ((_panelBelowIcon || !ShowsStatusBar) && menuBarIcon?.Bounds is { } icon)
        {
            var screen = MonitorLocator.At(GetScreens(), new PixelPoint(icon.X + (icon.Width / 2), icon.Y + (icon.Height / 2)), current.Monitor);
            var area = screen.WorkingArea;
            var iconRect = new Rect((icon.X - area.X) / screen.Scaling, 0, icon.Width / screen.Scaling, icon.Height / screen.Scaling);
            var screenArea = ScreenGeometry.ToUnits(area, screen.Scaling);
            var belowIcon = fullScreen
                ? PanelPlacement.FillArea(iconRect, screenArea, gap)
                : Sized(PanelPlacement.Compute(
                    iconRect,
                    screenArea,
                    new Size(WantedPanelWidth(), current.EffectivePanelHeight),
                    OverlaySettings.MinimumPanelHeight,
                    gap));
            _panelWindow.CanBeMoved = false;
            _panelWindow.Place(belowIcon, area, screen.Scaling);
            return;
        }

        var monitor = ResolveMonitor();
        var bar = BarSizeForPanel();
        var monitorArea = ScreenGeometry.ToUnits(monitor.WorkingArea, monitor.Scaling);
        _panelWindow.CanBeMoved = true;
        var placement = fullScreen
            ? PanelPlacement.FillArea(current.StatusBarX, current.StatusBarY, monitorArea, bar, gap)
            : Sized(PanelPlacement.Compute(
                current.StatusBarX,
                current.StatusBarY,
                monitorArea,
                bar,
                new Size(WantedPanelWidth(), current.EffectivePanelHeight),
                OverlaySettings.MinimumPanelHeight,
                gap));
        _panelWindow.Place(placement, monitor.WorkingArea, monitor.Scaling);
    }

    private void OnScreensChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(ApplyBounds);

    // The windows of the overlay are hidden and shown again, never closed: a closed one could not return.
    private void KeepOpen(WindowClosingEventArgs e, Action instead)
    {
        if (!_isExiting && !e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            instead();
        }
    }

    private async Task ExitAsync(bool restart)
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _ageTimer?.Stop();

        // A change of the settings file that is seen from now on would be read into a Meerkat that is gone.
        settings.StopWatching();
        await _lifetime.CancelAsync();
        if (restart)
        {
            applicationRestart.Request();
        }
        else
        {
            updates.InstallPendingOnExit();
        }

        if (_statusBarWindow is not null)
        {
            _statusBarWindow.Screens.Changed -= OnScreensChanged;
        }

        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive))
        {
            await StopWidgetAsync(hosted);
        }

        _paletteWindow?.Close();
        _settingsWindow?.Close();
        _panelWindow?.Close();
        _statusBarWindow?.Close();
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    /// <param name="SettingsKey">Key of the user's combination in the settings.</param>
    private sealed record HostedHotkey(string SettingsKey, WidgetHotkey Definition);

    private sealed class HostedWidget(IOverlayWidget widget, WidgetEntryViewModel entry, IReadOnlyList<HostedHotkey> hotkeys)
    {
        public IOverlayWidget Widget { get; } = widget;

        public WidgetEntryViewModel Entry { get; } = entry;

        public IReadOnlyList<HostedHotkey> Hotkeys { get; } = hotkeys;

        public bool IsActive { get; set; }

        /// <summary>When the widget was suspended, for the age shown with the resulting alert.</summary>
        public DateTimeOffset FailedSince { get; set; }
    }
}

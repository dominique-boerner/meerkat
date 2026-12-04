using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Edge;
using Meerkat.App.Hotkeys;
using Meerkat.App.Interop;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.App.Startup;
using Meerkat.App.Tray;
using Meerkat.App.Updates;
using Meerkat.Platform;
using Meerkat.Platform.Remote;
using Meerkat.Ssh;

namespace Meerkat.App.Overlay;

/// <summary>
/// The shell of Linux: it hosts the widgets and ties them to the status bar, the panel, the tray and the hotkeys.
/// The counterpart of the OverlayShell of Windows, without the updater.
/// </summary>
public sealed class OverlayShell(
    SettingsService settings,
    OverlayState state,
    StatusBarViewModel statusBar,
    PanelViewModel panel,
    OverlayCommands commands,
    WidgetReports widgetReports,
    MeerkatApps apps,
    IEnumerable<IOverlayWidget> widgets,
    HotkeyService hotkeys,
    TrayIconService tray,
    ApplicationRestart applicationRestart,
    IAutostart autostart,
    MachineRegistry machines,
    ISshClient ssh,
    PluginCatalog plugins,
    IServiceProvider services,
    IWindowSystem windowSystem,
    ErrorLog errorLog,
    Action shutdown)
{
    private const string TogglePanelHotkeyId = "toggle-panel";
    private const string ToggleVisibilityHotkeyId = "toggle-visibility";
    private const string ActionSearchHotkeyId = "search-actions";
    private const string ShellArea = "Meerkat";
    private const string ShellIcon = "";
    private const double MinimumOpacity = 0.2;

    private static readonly TimeSpan WidgetStopTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AgeRefreshInterval = TimeSpan.FromSeconds(30);

    private readonly List<HostedWidget> _hostedWidgets = [];
    private readonly AlertNews _news = new();

    private StatusBarWindow? _statusBarWindow;
    private PanelWindow? _panelWindow;
    private SettingsWindow? _settingsWindow;
    private ActionPaletteWindow? _paletteWindow;
    private EdgeDock? _edge;
    private StatusDisplayMode _appliedDisplay;
    private DispatcherTimer? _ageTimer;
    private List<HotkeyRegistration> _registrations = [];
    private string? _hotkeyWarning;
    private string? _announcedWarning;
    private bool _widgetsAreSynced;
    private bool _isExiting;

    internal StatusBarWindow? StatusBarWindow => _statusBarWindow;

    internal PanelWindow? PanelWindow => _panelWindow;

    internal SettingsWindow? SettingsWindow => _settingsWindow;

    internal ActionPaletteWindow? PaletteWindow => _paletteWindow;

    internal EdgeDock? Edge => _edge;

    /// <summary>The clock of the edge button; tests set their own before the start.</summary>
    internal Func<TimeSpan, Action, IDisposable>? EdgeClock { get; set; }

    /// <summary>How new alerts are told in the edge button mode; a notification of the desktop.</summary>
    internal Action<string>? Announce { get; set; }

    private bool IsEdgeMode => settings.Current.StatusDisplay == StatusDisplayMode.EdgeButton;

    public async Task StartAsync()
    {
        _statusBarWindow = new StatusBarWindow(windowSystem) { DataContext = statusBar };
        _statusBarWindow.BarMoved += (_, position) => SaveStatusBarPosition(position.X, position.Y);
        _statusBarWindow.Closing += (_, e) => KeepOpen(e, () => { });
        _panelWindow = new PanelWindow(windowSystem) { DataContext = panel };
        _panelWindow.Dismissed += (_, _) => SetPanelOpen(false);
        _panelWindow.Closing += (_, e) => KeepOpen(e, () => SetPanelOpen(false));
        _panelWindow.WidthRequested += (_, width) => ResizePanel(width);
        _panelWindow.WidthCommitted += (_, _) => SavePanelWidth();
        _edge = new EdgeDock(windowSystem, EdgeClock);
        _edge.OpenRequested += (_, _) => SetPanelOpen(true);
        _appliedDisplay = settings.Current.StatusDisplay;

        panel.CloseRequested += (_, _) => SetPanelOpen(false);
        statusBar.PanelToggleRequested += (_, _) => TogglePanel();
        statusBar.WidgetRequested += (_, widgetId) => ShowWidget(widgetId);
        statusBar.ActionRequested += (_, card) => RunAlertAction(card);
        statusBar.SetHiddenAlerts(settings.Current.HiddenAlerts);
        statusBar.HiddenAlertsChanged += (_, _) =>
        {
            SaveHiddenAlerts();
            _edge.SetAttention(EdgeAttention.From(statusBar));
        };
        panel.SettingsRequested += (_, _) => OpenSettings();
        tray.ToggleVisibilityRequested += (_, _) => ToggleVisibility();
        tray.TogglePanelRequested += (_, _) => TogglePanel();
        tray.SettingsRequested += (_, _) => OpenSettings();
        tray.ExitRequested += async (_, _) => await ExitAsync(restart: false);
        commands.SettingsRequested += (_, _) => OpenSettings();
        commands.MachinesRequested += (_, _) => OpenSettings(onMachines: true);
        commands.WidgetRequested += (_, widgetId) => ShowWidget(widgetId);
        hotkeys.Changed += (_, _) => OnHotkeysChanged();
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

        // Only what runs and works is read, and only where the user allowed it.
        widgetReports.Attach(() => _hostedWidgets
            .Where(hosted => hosted.IsActive && hosted.Entry.Failure is null)
            .Select(hosted => new RunningWidget(hosted.Widget, settings.Current.SharingWidgets.Contains(hosted.Entry.Id))));

        // After the widgets, so that what a plugin adds finds them, and before any of them starts.
        plugins.LoadExtensions(services);

        ReportPluginProblems();

        ApplyWidgetOrder(settings.Current.WidgetOrder);
        panel.OrderChanged += (_, _) => SaveWidgetOrder();

        ApplySettings();

        // The settings file may be edited by hand; what is saved there counts as much as a change in the window.
        settings.Reloaded += async (_, _) => await OnSettingsReloadedAsync();
        settings.Watch(reload => Dispatcher.UIThread.Post(reload));

        state.SetVisible(true);
        UpdateSurfaces();

        // Ages such as "4 min ago" move on even when no widget reports anything new.
        _ageTimer = new DispatcherTimer(AgeRefreshInterval, DispatcherPriority.Background, (_, _) => RefreshStatus());

        await SyncWidgetsAsync();
    }

    /// <summary>Does what another start of Meerkat asked for, such as "meerkat toggle".</summary>
    public void Execute(RemoteCommand command)
    {
        switch (command)
        {
            case RemoteCommand.TogglePanel:
                TogglePanel();
                break;
            case RemoteCommand.Search:
                OpenActionSearch();
                break;
            case RemoteCommand.ToggleVisibility:
                ToggleVisibility();
                break;
            case RemoteCommand.Quit:
                _ = ExitAsync(restart: false);
                break;
            default:
                InvokeRemoteHotkey(RemoteCommands.Get(command));
                break;
        }
    }

    private void InvokeRemoteHotkey(RemoteCommandInfo command)
    {
        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive))
        {
            if (hosted.Hotkeys.FirstOrDefault(hotkey => hotkey.SettingsKey == command.HotkeyId) is { } hotkey)
            {
                InvokeWidgetHotkey(hosted, hotkey);
                return;
            }
        }

        tray.ShowWarning($"{command.Title}: the widget that does this is switched off.");
    }

    private void RegisterWidget(IOverlayWidget widget)
    {
        try
        {
            var hosted = new HostedWidget(
                widget,
                new WidgetEntryViewModel(widget.Id, widget.Title, widget.Icon),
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

    /// <summary>Says once, at the start, that a plugin does not work; the settings tell which one and why.</summary>
    private void ReportPluginProblems()
    {
        var failed = plugins.Plugins.Where(plugin => plugin.Problems.Count > 0).Select(plugin => plugin.Name).ToList();
        if (failed.Count > 0)
        {
            tray.ShowWarning($"{string.Join(", ", failed)}: {(failed.Count == 1 ? "this plugin does" : "these plugins do")} not work. The settings tell why.");
        }
    }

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

        // Only running widgets answer their hotkeys. The desktop is asked for none before it is known which
        // run, as it may ask the user about each request.
        _widgetsAreSynced = true;
        ApplyHotkeys();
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

        statusBar.Update(reports, DateTimeOffset.Now, state.PanelHotkeyText, notice: null);
        panel.SetAttentionCount(reports.Sum(report => report.Alerts.Count));
        _edge?.SetAttention(EdgeAttention.From(statusBar));
        AnnounceNews(reports);

        // What a widget lets others read follows its state, and so does who may read it.
        widgetReports.Refresh();
    }

    // The status bar brings a card for what is new; without it a notification does.
    private void AnnounceNews(IReadOnlyList<WidgetSnapshot> reports)
    {
        // Taken in either mode, so that switching does not announce what is long known.
        var news = _news.Take(reports, statusBar.HiddenAlerts, DateTimeOffset.Now);

        // With the panel open the user sees the alerts there.
        if (news.Count > 0 && IsEdgeMode && state.IsVisible && !state.IsPanelOpen)
        {
            (Announce ?? tray.ShowWarning)(AlertNews.Describe(news));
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

    private void OpenErrorLog() => Open(AppPaths.ErrorLogFile, "Opening the error log failed");

    // Handed to the desktop, which opens it with whatever the user chose for such files.
    private void Open(string path, string failure)
    {
        try
        {
            DesktopOpen.Open(path);
        }
        catch (Exception exception)
        {
            errorLog.Write(failure, exception);
        }
    }

    // The windows of the overlay are hidden and shown again, never closed: a closed one could not return.
    private void KeepOpen(WindowClosingEventArgs e, Action instead)
    {
        if (!_isExiting && !e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            instead();
        }
    }

    private void TogglePanel() => SetPanelOpen(!state.IsPanelOpen);

    /// <summary>Opens the search for what the widgets offer to do, above whatever the user works in.</summary>
    private void OpenActionSearch()
    {
        if (_paletteWindow is not null)
        {
            windowSystem.Activate(_paletteWindow);
            return;
        }

        ShowActionSearch();
    }

    private ActionPaletteViewModel ShowActionSearch()
    {
        var viewModel = new ActionPaletteViewModel(CollectActions(), [.. settings.Current.RecentActions]);
        viewModel.ActionUsed += (_, key) => RememberAction(key);
        viewModel.WidgetRequested += (_, widgetId) => ShowWidget(widgetId);
        var window = new ActionPaletteWindow(viewModel, windowSystem);
        window.Closed += (_, _) =>
        {
            if (_paletteWindow == window)
            {
                _paletteWindow = null;
            }
        };
        _paletteWindow = window;
        window.Open();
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
            Hint = state.VisibilityHotkeyText,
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

        Save("Remembering the last action failed");
    }

    private void Save(string failure)
    {
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write(failure, exception);
        }
    }

    /// <summary>Opens the panel on the page of a widget; without an id the panel opens where it was left.</summary>
    private void ShowWidget(string? widgetId)
    {
        if (_hostedWidgets.FirstOrDefault(hosted => hosted.IsActive && hosted.Entry.Id == widgetId) is { } hosted)
        {
            panel.SelectCommand.Execute(hosted.Entry);
        }

        // An open panel is brought forward as well: the click came from the status bar, which never takes the focus.
        if (state.IsPanelOpen && _panelWindow is not null)
        {
            windowSystem.Activate(_panelWindow);
        }

        SetPanelOpen(true);
    }

    private void SetPanelOpen(bool isOpen, bool animated = true)
    {
        if (_panelWindow is null || state.IsPanelOpen == isOpen || (isOpen && _isExiting))
        {
            return;
        }

        // The state is set first: hiding the window deactivates it, which would otherwise ask to close it again.
        state.SetPanelOpen(isOpen);

        // The strip at the edge would lie over the open panel, which has its scroll bar there.
        UpdateSurfaces();
        if (isOpen)
        {
            _panelWindow.MoveToBounds(ResolvePanelBounds());
            _panelWindow.Open();
        }
        else
        {
            _panelWindow.Dismiss(animated);
        }
    }

    private IReadOnlyList<ScreenInfo> GetScreens() => MonitorLocator.From(_statusBarWindow!.Screens);

    private Avalonia.PixelRect ResolvePanelBounds()
    {
        // With the edge button the panel belongs next to it, whatever monitor the status bar would be on.
        var monitor = IsEdgeMode
            ? EdgeGeometry.Outermost(GetScreens(), settings.Current.Monitor)
            : MonitorLocator.Resolve(GetScreens(), settings.Current.Monitor);
        return ScreenGeometry.DockRight(monitor.WorkingArea, monitor.Scaling, settings.Current.EffectivePanelWidth);
    }

    private void ResizePanel(double? width)
    {
        settings.Current.PanelWidth = width ?? OverlaySettings.DefaultPanelWidth;
        _panelWindow?.MoveToBounds(ResolvePanelBounds());
    }

    private void SavePanelWidth()
    {
        // Keep what is stored within the limits that were applied while dragging.
        settings.Current.PanelWidth = settings.Current.EffectivePanelWidth;
        Save("Saving the panel width failed");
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
        Save("Saving the widget order failed");
        RefreshStatus();
    }

    private void SaveStatusBarPosition(double x, double y)
    {
        settings.Current.StatusBarX = x;
        settings.Current.StatusBarY = y;
        Save("Saving the status bar position failed");
    }

    private void ToggleVisibility()
    {
        if (_statusBarWindow is null || _isExiting)
        {
            return;
        }

        if (state.IsVisible)
        {
            // Everything disappears at once; a panel still sliding out would look like a glitch.
            SetPanelOpen(false, animated: false);
        }

        state.SetVisible(!state.IsVisible);
        UpdateSurfaces();

        // With the edge button there is otherwise nothing to see of having been shown again.
        if (state.IsVisible)
        {
            _edge?.Peek();
        }
    }

    /// <summary>Puts on the screen what belongs there: the status bar, or the watched edge, or neither.</summary>
    private void UpdateSurfaces()
    {
        if (_statusBarWindow is null || _edge is null || _isExiting)
        {
            return;
        }

        if (!state.IsVisible || IsEdgeMode)
        {
            _statusBarWindow.Conceal();
        }
        else if (!_statusBarWindow.IsVisible)
        {
            _statusBarWindow.Reveal();
        }

        if (IsEdgeMode && state.IsVisible && !state.IsPanelOpen)
        {
            _edge.Arm();
        }
        else
        {
            _edge.Disarm();
        }
    }

    private void OpenSettings(bool onMachines = false)
    {
        if (_statusBarWindow is null || _isExiting)
        {
            return;
        }

        // Asked for from the panel, the settings open where the user is: on the page of the widget shown there.
        var widgetId = state.IsPanelOpen && !onMachines ? panel.SelectedWidget?.Id : null;
        if (_settingsWindow is null)
        {
            var window = new SettingsWindow { DataContext = CreateSettingsViewModel() };
            window.ConfigureShortcutsRequested += async (_, _) => await hotkeys.ConfigureAsync();
            window.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow = window;
            ShowShortcuts();
            window.Show();
        }

        if (_settingsWindow.DataContext is SettingsViewModel viewModel)
        {
            if (onMachines)
            {
                viewModel.SelectMachines();
            }
            else if (widgetId is not null)
            {
                viewModel.SelectWidget(widgetId);
            }
        }

        windowSystem.Activate(_settingsWindow);
    }

    private SettingsViewModel CreateSettingsViewModel()
    {
        var viewModel = new SettingsViewModel(
            settings,
            MonitorLocator.GetOptions(GetScreens()),
            [.. _hostedWidgets.Select(hosted => new WidgetPageViewModel(
                hosted.Entry.Id,
                hosted.Entry.Title,
                !settings.Current.DisabledWidgets.Contains(hosted.Entry.Id),
                CreateSettingsView(hosted),
                settings.Current.SharingWidgets.Contains(hosted.Entry.Id),
                DescribeReports(hosted)))],
            new UpdateViewModel(),
            new MachinesPageViewModel(machines, ssh, SshConfigFile.ReadHostAliases(SshConfigFile.DefaultPath)),
            [.. _hostedWidgets.SelectMany(hosted => hosted.Hotkeys.Select(hotkey => new WidgetHotkeyViewModel(
                hotkey.SettingsKey,
                hotkey.Definition.Title,
                hosted.Entry.Title,
                HotkeyGesture.ToDisplayText(GetGestureText(hotkey)),
                hosted.Entry.Id)))],
            autostart,
            _hotkeyWarning,
            [.. plugins.Plugins.Select(plugin => new PluginViewModel(plugin, apps.Describe(plugin.Name)))],
            canHideFromScreenCapture: false)
        {
            SuspendHotkeys = hotkeys.Suspend,
            OpenSettingsFile = OpenSettingsFile,
            OpenPluginsFolder = OpenPluginsFolder,
        };
        viewModel.Applied += async (_, _) =>
        {
            ApplySettings();
            viewModel.HotkeyWarning = _hotkeyWarning;
            await SyncWidgetsAsync();
        };
        return viewModel;
    }

    private string? DescribeReports(HostedWidget hosted)
    {
        try
        {
            return hosted.Widget.ReportsDescription;
        }
        catch (Exception exception)
        {
            errorLog.Write($"Widget '{hosted.Entry.Id}' failed to say what it shares", exception);
            return null;
        }
    }

    private Control? CreateSettingsView(HostedWidget hosted)
    {
        try
        {
            return hosted.Widget.SettingsPage?.CreateView();
        }
        catch (Exception exception)
        {
            errorLog.Write($"Widget '{hosted.Entry.Id}' failed to create its settings page", exception);
            return null;
        }
    }

    private void OpenSettingsFile()
    {
        // Somebody who never changed a setting has no file yet; it is written so that there is one to open.
        Save("Writing the settings file failed");
        Open(settings.FilePath, "Opening the settings file failed");
    }

    private void OpenPluginsFolder()
    {
        try
        {
            // Nobody has the folder before the first plugin; it is created so that there is a place to put one.
            Directory.CreateDirectory(AppPaths.UserPluginDirectory);
        }
        catch (Exception exception)
        {
            errorLog.Write("Creating the plugins folder failed", exception);
            return;
        }

        Open(AppPaths.UserPluginDirectory, "Opening the plugins folder failed");
    }

    private void SaveHiddenAlerts()
    {
        settings.Current.HiddenAlerts = new Dictionary<string, DateTimeOffset?>(statusBar.HiddenAlerts);
        Save("Remembering the cards that were put away failed");
    }

    /// <summary>Follows settings that were changed in the file instead of in the window.</summary>
    private async Task OnSettingsReloadedAsync()
    {
        if (_isExiting)
        {
            return;
        }

        ApplyWidgetOrder(settings.Current.WidgetOrder);
        statusBar.SetHiddenAlerts(settings.Current.HiddenAlerts);
        ApplySettings();
        await SyncWidgetsAsync();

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
            ShowShortcuts();
        }
    }

    private void ApplySettings()
    {
        if (_statusBarWindow is null)
        {
            return;
        }

        var current = settings.Current;
        _statusBarWindow.BarOpacity = Math.Clamp(current.Opacity, MinimumOpacity, 1.0);
        _statusBarWindow.SetPosition(current.StatusBarX, current.StatusBarY);
        if (_edge is not null)
        {
            _edge.Opacity = _statusBarWindow.BarOpacity;
        }

        ApplyBounds();
        var isSwitched = _appliedDisplay != current.StatusDisplay;
        _appliedDisplay = current.StatusDisplay;
        UpdateSurfaces();

        // Shows once where the button of the mode just chosen is.
        if (isSwitched)
        {
            _edge?.Peek();
        }

        ApplyHotkeys();
        RefreshStatus();
    }

    private void ApplyHotkeys()
    {
        if (!_widgetsAreSynced)
        {
            return;
        }

        var current = settings.Current;
        _registrations =
        [
            new(TogglePanelHotkeyId, "Open or close the panel", current.TogglePanelHotkey, TogglePanel),
            new(ToggleVisibilityHotkeyId, "Show or hide Meerkat", current.ToggleVisibilityHotkey, ToggleVisibility),
            new(ActionSearchHotkeyId, "Search actions", current.ActionSearchHotkey, OpenActionSearch),
        ];
        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive))
        {
            _registrations.AddRange(hosted.Hotkeys.Select(hotkey => new HotkeyRegistration(
                hotkey.SettingsKey,
                $"{hosted.Entry.Title}: {hotkey.Definition.Title}",
                GetGestureText(hotkey),
                () => InvokeWidgetHotkey(hosted, hotkey))));
        }

        hotkeys.Apply(_registrations);
    }

    private void OnHotkeysChanged()
    {
        state.SetHotkeyTexts(hotkeys.TriggerText(TogglePanelHotkeyId), hotkeys.TriggerText(ToggleVisibilityHotkeyId));
        _hotkeyWarning = DescribeHotkeyProblem();

        // The desktop answers on several occasions; the same warning is announced only once.
        if (_hotkeyWarning is not null && _hotkeyWarning != _announcedWarning)
        {
            _announcedWarning = _hotkeyWarning;
            tray.ShowWarning(_hotkeyWarning);
        }

        if (_settingsWindow?.DataContext is SettingsViewModel viewModel)
        {
            viewModel.HotkeyWarning = _hotkeyWarning;
            ShowShortcuts();
        }

        RefreshStatus();
    }

    private string? DescribeHotkeyProblem()
    {
        if (hotkeys.Problem is { } problem)
        {
            return $"There are no global hotkeys. {problem.TrimEnd('.')}. Bind the commands \"meerkat toggle\", \"meerkat search\" and "
                + "\"meerkat visibility\" to keys in the system settings instead.";
        }

        var unassigned = _registrations
            .Where(registration => hotkeys.TriggerText(registration.Id).Length == 0)
            .Select(registration => registration.Description)
            .ToList();
        return unassigned.Count > 0
            ? $"No keys are assigned yet to: {string.Join(", ", unassigned)}. They can be assigned in the system settings."
            : null;
    }

    private void ShowShortcuts() => _settingsWindow?.ShowShortcuts(
        _registrations.ToDictionary(registration => registration.Id, registration => hotkeys.TriggerText(registration.Id)),
        hotkeys.CanConfigure);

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

        _statusBarWindow.SetWorkingArea(MonitorLocator.Resolve(GetScreens(), settings.Current.Monitor).WorkingArea);
        _edge?.SetMonitor(EdgeGeometry.Outermost(GetScreens(), settings.Current.Monitor));
        if (state.IsPanelOpen)
        {
            _panelWindow?.MoveToBounds(ResolvePanelBounds());
        }
    }

    private void OnScreensChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(ApplyBounds);

    private async Task ExitAsync(bool restart)
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _ageTimer?.Stop();
        if (restart)
        {
            applicationRestart.Request();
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
        _edge?.Close();
        shutdown();
    }

    /// <param name="SettingsKey">Key of the user's combination in the settings, and the id the desktop knows it by.</param>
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

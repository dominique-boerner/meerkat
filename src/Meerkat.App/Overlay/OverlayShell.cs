using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Hotkeys;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.App.Startup;
using Meerkat.App.Tray;
using Meerkat.App.Updates;
using Meerkat.Ssh;
using Microsoft.Win32;

namespace Meerkat.App.Overlay;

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
    UpdateService updates,
    UpdateViewModel updateViewModel,
    ApplicationRestart applicationRestart,
    IAutostart autostart,
    MachineRegistry machines,
    ISshClient ssh,
    PluginCatalog plugins,
    IServiceProvider services,
    CaptureExclusion captureExclusion,
    ErrorLog errorLog)
{
    private const int TogglePanelHotkeyId = 1;
    private const int ToggleVisibilityHotkeyId = 2;
    private const int ActionSearchHotkeyId = 3;
    private const string ShellArea = "Meerkat";
    private const string ShellIcon = "\uE713";

    // Ids of widget hotkeys start here, clear of the shell's own.
    private const int FirstWidgetHotkeyId = 100;
    private const double MinimumOpacity = 0.2;

    private static readonly TimeSpan WidgetStopTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AgeRefreshInterval = TimeSpan.FromSeconds(30);

    private readonly List<HostedWidget> _hostedWidgets = [];
    private readonly CancellationTokenSource _lifetime = new();

    private StatusBarWindow? _statusBarWindow;
    private PanelWindow? _panelWindow;
    private SettingsWindow? _settingsWindow;
    private ActionPaletteWindow? _paletteWindow;
    private DispatcherTimer? _ageTimer;
    private string? _hotkeyWarning;
    private bool _isExiting;
    private int _nextHotkeyId = FirstWidgetHotkeyId;

    public async Task StartAsync()
    {
        _statusBarWindow = new StatusBarWindow { DataContext = statusBar };
        _statusBarWindow.PositionChanged += (_, position) => SaveStatusBarPosition(position.X, position.Y);
        _panelWindow = new PanelWindow { DataContext = panel };
        _panelWindow.Dismissed += (_, _) => SetPanelOpen(false);
        _panelWindow.WidthRequested += (_, width) => ResizePanel(width);
        _panelWindow.WidthCommitted += (_, _) => SavePanelWidth();

        panel.CloseRequested += (_, _) => SetPanelOpen(false);
        statusBar.PanelToggleRequested += (_, _) => TogglePanel();
        statusBar.WidgetRequested += (_, widgetId) => ShowWidget(widgetId);
        statusBar.ActionRequested += (_, card) => RunAlertAction(card);
        statusBar.SetHiddenAlerts(settings.Current.HiddenAlerts);
        statusBar.HiddenAlertsChanged += (_, _) => SaveHiddenAlerts();
        panel.SettingsRequested += (_, _) => OpenSettings();
        tray.ToggleVisibilityRequested += (_, _) => ToggleVisibility();
        tray.TogglePanelRequested += (_, _) => TogglePanel();
        tray.SettingsRequested += (_, _) => OpenSettings();
        tray.ExitRequested += async (_, _) => await ExitAsync(restart: false);
        commands.SettingsRequested += (_, _) => OpenSettings();
        commands.MachinesRequested += (_, _) => OpenSettings(onMachines: true);
        commands.WidgetRequested += (_, widgetId) => ShowWidget(widgetId);
        updates.RestartRequested += async (_, _) => await ExitAsync(restart: true);
        updateViewModel.PropertyChanged += (_, _) => RefreshStatus();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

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
        _statusBarWindow.Show();

        // The settings file may be edited by hand; what is saved there counts as much as a change in the window.
        var dispatcher = _statusBarWindow.Dispatcher;
        settings.Reloaded += async (_, _) => await OnSettingsReloadedAsync();
        settings.Watch(reload => dispatcher.BeginInvoke(reload));

        // Showing the window lets WPF apply its own initial placement, so the monitor bounds are enforced again.
        _statusBarWindow.MoveToBounds(MonitorLocator.ResolveWorkingArea(settings.Current.Monitor));
        state.SetVisible(true);

        // Ages such as "4 min ago" move on even when no widget reports anything new.
        _ageTimer = new DispatcherTimer(AgeRefreshInterval, DispatcherPriority.Background, (_, _) => RefreshStatus(), _statusBarWindow.Dispatcher);

        _ = updates.RunAsync(_lifetime.Token);
        await SyncWidgetsAsync();
        RefreshStatus();
    }

    private void RegisterWidget(IOverlayWidget widget)
    {
        try
        {
            var hosted = new HostedWidget(
                widget,
                new WidgetEntryViewModel(widget.Id, widget.Title, widget.Icon),
                [.. widget.Hotkeys.Select(hotkey => new HostedHotkey(_nextHotkeyId++, $"{widget.Id}/{hotkey.Id}", hotkey))]);

            // Widgets may report from a background thread; everything the shell shows is updated on the UI thread.
            widget.StatusChanged += (_, _) => _statusBarWindow?.Dispatcher.BeginInvoke(RefreshStatus);
            _hostedWidgets.Add(hosted);
        }
        catch (Exception exception)
        {
            // Without id and title the widget can neither be shown nor configured, so it is skipped entirely.
            errorLog.Write($"Widget {widget.GetType().FullName} could not be registered", exception);
        }
    }

    /// <summary>
    /// Says once, at the start, that a plugin does not work or waits to be approved; the settings tell
    /// which one and why.
    /// </summary>
    private void ReportPluginProblems()
    {
        var messages = new List<string>();
        var waiting = plugins.Plugins.Where(plugin => plugin.Approval is PluginApproval.Waiting or PluginApproval.Changed).Select(plugin => plugin.Name).ToList();
        if (waiting.Count > 0)
        {
            messages.Add($"{string.Join(", ", waiting)}: not loaded until you approve {(waiting.Count == 1 ? "it" : "them")} in the settings.");
        }

        var failed = plugins.Plugins.Where(plugin => plugin.Problems.Count > 0).Select(plugin => plugin.Name).ToList();
        if (failed.Count > 0)
        {
            messages.Add($"{string.Join(", ", failed)}: {(failed.Count == 1 ? "this plugin does" : "these plugins do")} not work. The settings tell why.");
        }

        if (messages.Count > 0)
        {
            tray.ShowWarning(string.Join(Environment.NewLine, messages));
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

        // Only running widgets answer their hotkeys.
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

        statusBar.Update(reports, DateTimeOffset.Now, state.PanelHotkeyText, updateViewModel.Notice);
        panel.SetAttentionCount(reports.Sum(report => report.Alerts.Count));

        // What a widget lets others read follows its state, and so does who may read it.
        widgetReports.Refresh();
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
            Process.Start(new ProcessStartInfo(AppPaths.ErrorLogFile) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            errorLog.Write("Opening the error log failed", exception);
        }
    }

    private void TogglePanel() => SetPanelOpen(!state.IsPanelOpen);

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
        _paletteWindow = new ActionPaletteWindow(viewModel);
        _paletteWindow.Closed += (_, _) => _paletteWindow = null;
        _paletteWindow.Show();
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
            Hint = HotkeyGesture.ToDisplayText(settings.Current.ToggleVisibilityHotkey),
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

    private void SetPanelOpen(bool isOpen, bool animated = true)
    {
        if (_panelWindow is null || state.IsPanelOpen == isOpen)
        {
            return;
        }

        // The state is set first: hiding the window deactivates it, which would otherwise ask to close it again.
        state.SetPanelOpen(isOpen);
        if (isOpen)
        {
            _panelWindow.MoveToBounds(MonitorLocator.ResolvePanelBounds(settings.Current.Monitor, settings.Current.EffectivePanelWidth));
            _panelWindow.Open();
        }
        else
        {
            _panelWindow.Dismiss(animated);
        }
    }

    private void ResizePanel(double? width)
    {
        settings.Current.PanelWidth = width ?? OverlaySettings.DefaultPanelWidth;
        _panelWindow?.MoveToBounds(MonitorLocator.ResolvePanelBounds(settings.Current.Monitor, settings.Current.EffectivePanelWidth));
    }

    private void SavePanelWidth()
    {
        // Keep what is stored within the limits that were applied while dragging.
        settings.Current.PanelWidth = settings.Current.EffectivePanelWidth;
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving the panel width failed", exception);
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
        try
        {
            settings.Save();
        }
        catch (Exception exception)
        {
            errorLog.Write("Saving the status bar position failed", exception);
        }
    }

    private void ToggleVisibility()
    {
        if (_statusBarWindow is null)
        {
            return;
        }

        if (state.IsVisible)
        {
            // Everything disappears at once; a panel still sliding out would look like a glitch.
            SetPanelOpen(false, animated: false);
            _statusBarWindow.Hide();
        }
        else
        {
            _statusBarWindow.Show();
        }

        state.SetVisible(!state.IsVisible);
    }

    private void OpenSettings(bool onMachines = false)
    {
        // Asked for from the panel, the settings open where the user is: on the page of the widget shown there.
        var widgetId = state.IsPanelOpen && !onMachines ? panel.SelectedWidget?.Id : null;
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow { DataContext = CreateSettingsViewModel() };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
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

        _settingsWindow.Activate();
    }

    private SettingsViewModel CreateSettingsViewModel()
    {
        var viewModel = new SettingsViewModel(
            settings,
            MonitorLocator.GetOptions(),
            [.. _hostedWidgets.Select(hosted => new WidgetPageViewModel(
                hosted.Entry.Id,
                hosted.Entry.Title,
                !settings.Current.DisabledWidgets.Contains(hosted.Entry.Id),
                CreateSettingsView(hosted),
                settings.Current.SharingWidgets.Contains(hosted.Entry.Id),
                DescribeReports(hosted)))],
            updateViewModel,
            new MachinesPageViewModel(machines, ssh, SshConfigFile.ReadHostAliases(SshConfigFile.DefaultPath)),
            [.. _hostedWidgets.SelectMany(hosted => hosted.Hotkeys.Select(hotkey => new WidgetHotkeyViewModel(
                hotkey.SettingsKey,
                hotkey.Definition.Title,
                hosted.Entry.Title,
                HotkeyGesture.ToDisplayText(GetGestureText(hotkey)),
                hosted.Entry.Id)))],
            autostart,
            _hotkeyWarning,
            [.. plugins.Plugins.Select(plugin => new PluginViewModel(plugin, plugins, errorLog, apps.Describe(plugin.Name)))],
            CaptureExclusion.IsSupported)
        {
            SuspendHotkeys = hotkeys.Suspend,
            OpenSettingsFile = OpenSettingsFile,
            OpenPluginsFolder = OpenPluginsFolder,
            RestartApplication = () => _ = ExitAsync(restart: true),
        };
        viewModel.Applied += async (_, _) =>
        {
            ApplySettings();
            viewModel.HotkeyWarning = _hotkeyWarning;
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

    private FrameworkElement? CreateSettingsView(HostedWidget hosted)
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

    private void OpenPluginsFolder()
    {
        try
        {
            // Nobody has the folder before the first plugin; it is created so that there is a place to put one.
            Directory.CreateDirectory(AppPaths.UserPluginDirectory);
            Process.Start(new ProcessStartInfo(AppPaths.UserPluginDirectory) { UseShellExecute = true });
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
        _statusBarWindow.Opacity = Math.Clamp(current.Opacity, MinimumOpacity, 1.0);
        _statusBarWindow.SetPosition(current.StatusBarX, current.StatusBarY);
        ApplyBounds();

        ApplyHotkeys();
        RefreshStatus();
    }

    private void ApplyHotkeys()
    {
        var current = settings.Current;
        var failedHotkeys = new List<string>();
        RegisterHotkey(TogglePanelHotkeyId, current.TogglePanelHotkey, TogglePanel, failedHotkeys);
        RegisterHotkey(ToggleVisibilityHotkeyId, current.ToggleVisibilityHotkey, ToggleVisibility, failedHotkeys);
        RegisterHotkey(ActionSearchHotkeyId, current.ActionSearchHotkey, OpenActionSearch, failedHotkeys);
        foreach (var hosted in _hostedWidgets)
        {
            foreach (var hotkey in hosted.Hotkeys)
            {
                if (hosted.IsActive)
                {
                    RegisterHotkey(hotkey.NativeId, GetGestureText(hotkey), () => InvokeWidgetHotkey(hosted, hotkey), failedHotkeys);
                }
                else
                {
                    hotkeys.Unregister(hotkey.NativeId);
                }
            }
        }

        state.SetHotkeyTexts(
            HotkeyGesture.ToDisplayText(current.TogglePanelHotkey),
            HotkeyGesture.ToDisplayText(current.ToggleVisibilityHotkey));

        var warning = failedHotkeys.Count > 0
            ? $"{string.Join(" and ", failedHotkeys)} could not be registered; another application may already be using it."
            : null;

        // Hotkeys are applied on several occasions; the same warning is announced only once.
        if (warning is not null && warning != _hotkeyWarning)
        {
            tray.ShowWarning(warning);
        }

        _hotkeyWarning = warning;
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
        var monitor = settings.Current.Monitor;
        _statusBarWindow?.MoveToBounds(MonitorLocator.ResolveWorkingArea(monitor));
        if (state.IsPanelOpen)
        {
            _panelWindow?.MoveToBounds(MonitorLocator.ResolvePanelBounds(monitor, settings.Current.EffectivePanelWidth));
        }
    }

    private void RegisterHotkey(int id, string text, Action handler, List<string> failures)
    {
        if (!HotkeyGesture.TryParse(text, out var gesture) || !hotkeys.Register(id, gesture, handler))
        {
            failures.Add(HotkeyGesture.ToDisplayText(text));
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        _statusBarWindow?.Dispatcher.BeginInvoke(ApplyBounds);

    private async Task ExitAsync(bool restart)
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _ageTimer?.Stop();
        await _lifetime.CancelAsync();
        if (restart)
        {
            applicationRestart.Request();
        }
        else
        {
            updates.InstallPendingOnExit();
        }

        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        foreach (var hosted in _hostedWidgets.Where(hosted => hosted.IsActive))
        {
            await StopWidgetAsync(hosted);
        }

        _paletteWindow?.Close();
        _settingsWindow?.Close();
        _panelWindow?.Close();
        _statusBarWindow?.Close();
        Application.Current.Shutdown();
    }

    /// <param name="NativeId">Id under which the hotkey is registered with Windows.</param>
    /// <param name="SettingsKey">Key of the user's combination in the settings.</param>
    private sealed record HostedHotkey(int NativeId, string SettingsKey, WidgetHotkey Definition);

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

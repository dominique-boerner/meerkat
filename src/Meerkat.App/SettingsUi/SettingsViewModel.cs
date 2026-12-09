using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.Platform;
using Meerkat.App.Updates;

namespace Meerkat.App.SettingsUi;

public sealed record MonitorOption(string? DeviceName, string DisplayName);

public sealed record ChannelOption(UpdateChannel Channel, string DisplayName);

/// <summary>A widget as the settings show it: whether it is switched on, and its own settings if it has any.</summary>
/// <param name="id">The id of the widget.</param>
/// <param name="title">The name of the widget, which is also what its entry is called.</param>
/// <param name="isEnabled">Whether the widget is switched on.</param>
/// <param name="view">The settings page of the widget; null for a widget that has nothing to configure.</param>
public sealed partial class WidgetPageViewModel(string id, string title, bool isEnabled, Control? view = null) : ObservableObject
{
    [ObservableProperty]
    private bool _isEnabled = isEnabled;

    public string Id { get; } = id;

    public string Title { get; } = title;

    public Control? View { get; } = view;

    public bool HasView => View is not null;

    /// <summary>True for a widget a plugin added; the navigation says so.</summary>
    public bool IsFromPlugin { get; init; }
}

/// <summary>An entry of the settings navigation and the page it opens.</summary>
/// <param name="title">What the entry is called.</param>
/// <param name="widget">The widget the page belongs to; null for the pages of the shell.</param>
/// <param name="badge">Marks the entry while an update is pending.</param>
public sealed partial class NavigationItem(string title, WidgetPageViewModel? widget = null, UpdateViewModel? badge = null) : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public string Title { get; } = title;

    public WidgetPageViewModel? Widget { get; } = widget;

    /// <summary>Marks the entry while an update is pending.</summary>
    public UpdateViewModel? Badge { get; } = badge;

    /// <summary>True for the first widget: a line sets the widgets apart from the pages of the shell.</summary>
    public bool StartsGroup { get; init; }

    /// <summary>True for the page of a widget a plugin added.</summary>
    public bool IsFromPlugin => Widget?.IsFromPlugin == true;
}

/// <summary>A hotkey offered by a widget, as edited in the settings.</summary>
/// <param name="settingsKey">Key under which the chosen combination is stored.</param>
/// <param name="widgetId">The widget the hotkey belongs to; it is only offered while that widget is enabled.</param>
public sealed partial class WidgetHotkeyViewModel(string settingsKey, string title, string widgetTitle, string gesture, string? widgetId = null) : ObservableObject
{
    [ObservableProperty]
    private string _gesture = gesture;

    [ObservableProperty]
    private bool _isAvailable = true;

    public string? WidgetId { get; } = widgetId;

    public string SettingsKey { get; } = settingsKey;

    public string Title { get; } = title;

    public string WidgetTitle { get; } = widgetTitle;
}

/// <summary>A plugin as the settings show it: what it is, what it added, or why it does not work.</summary>
public sealed partial class PluginViewModel : ObservableObject
{
    // What stands where a plugin without a widget has no icon of its own: a package.
    public const string DefaultIcon = "";

    private readonly Uri? _repository;
    private readonly bool _wasEnabled;

    /// <summary>Whether the plugin is loaded the next time Meerkat starts.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsRestart), nameof(RestartNote))]
    private bool _isEnabled;

    /// <summary>True once the user asked to remove the plugin: its folder goes when Meerkat starts the next time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsRestart), nameof(RestartNote), nameof(CanAskToRemove))]
    private bool _isRemovalPending;

    /// <summary>True while the card asks whether the plugin is really to be removed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAskToRemove))]
    private bool _isConfirmingRemoval;

    /// <param name="extensions">What the plugin added to Meerkat besides widgets, a line each.</param>
    /// <param name="listed">What the list of plugins says about it, for a plugin that says nothing about itself.</param>
    public PluginViewModel(PluginInfo plugin, IReadOnlyList<string>? extensions = null, PluginDescription? listed = null)
    {
        var description = plugin.Description ?? listed;
        var adds = new[]
        {
            plugin.Widgets.Count > 0 ? $"Adds {string.Join(", ", plugin.Widgets)}" : null,
            extensions is { Count: > 0 } ? $"Extends Meerkat with {string.Join(", ", extensions)}" : null,
        }.OfType<string>().ToList();
        Name = plugin.Name;
        Title = description?.Name ?? plugin.Name;
        Byline = description is null ? null : $"{plugin.Name} · by {description.Author}";
        Version = plugin.Version;
        Summary = description?.Description;
        Adds = adds.Count > 0 ? string.Join(Environment.NewLine, adds) : null;
        Problems = plugin.Problems.Count > 0 ? string.Join(Environment.NewLine, plugin.Problems) : null;
        Detail = string.Join(Environment.NewLine, adds.Concat(plugin.Problems));
        IsLoaded = adds.Count > 0;
        IsOff = plugin.IsDisabled;
        Directory = plugin.Directory;
        _repository = description?.Repository;
        _wasEnabled = !plugin.IsDisabled;
        _isEnabled = _wasEnabled;
    }

    /// <summary>The name of the folder of the plugin, and of its assembly.</summary>
    public string Name { get; }

    /// <summary>What the plugin calls itself; the name of its folder where it says nothing.</summary>
    public string Title { get; }

    /// <summary>The name of its folder and who wrote it; null where the title already is that name.</summary>
    public string? Byline { get; }

    public string? Version { get; }

    /// <summary>What the plugin does, in the words of its author; null where it says nothing.</summary>
    public string? Summary { get; }

    /// <summary>The widgets the plugin added and what else it extends; null if it added nothing.</summary>
    public string? Adds { get; }

    /// <summary>What went wrong, a line each; null when all of it works.</summary>
    public string? Problems { get; }

    public bool HasProblem => Problems is not null;

    /// <summary>False if nothing of the plugin is in use.</summary>
    public bool IsLoaded { get; }

    /// <summary>True for a plugin that was not loaded because the user switched it off.</summary>
    public bool IsOff { get; }

    /// <summary>In a word, how the plugin does.</summary>
    public string State => IsOff ? "Off" : !IsLoaded ? "Not loaded" : HasProblem ? "Has problems" : "Active";

    /// <summary>The widgets the plugin added and what else it extends, and below them whatever went wrong.</summary>
    public string Detail { get; }

    public string Directory { get; }

    /// <summary>The icon of its first widget, as a glyph of the icon font.</summary>
    public string Icon { get; init; } = DefaultIcon;

    /// <summary>Shows the settings of the widget the plugin added; null for a plugin without one.</summary>
    public Action? ShowSettings { get; init; }

    /// <summary>Opens a folder in the file manager.</summary>
    public Action<string>? OpenFolder { get; init; }

    /// <summary>Opens a website in the browser.</summary>
    public Action<Uri>? OpenUrl { get; init; }

    /// <summary>Opens the file Meerkat writes what went wrong into.</summary>
    public Action? ShowLog { get; init; }

    /// <summary>Notes whether the plugin is loaded from the next start on; null where that cannot be chosen.</summary>
    public Action<bool>? SetEnabled { get; init; }

    /// <summary>
    /// Notes that the folder of the plugin is to be removed at the next start, or takes that back; null
    /// for a plugin the user did not install, such as one an administrator put next to the program.
    /// </summary>
    public Action<bool>? SetRemoval { get; init; }

    public bool CanShowSettings => ShowSettings is not null;

    public bool CanOpenFolder => OpenFolder is not null;

    public bool CanOpenRepository => _repository is not null && OpenUrl is not null;

    /// <summary>The log is where the reasons are, so it is only offered for a plugin that has a problem.</summary>
    public bool CanShowLog => HasProblem && ShowLog is not null;

    public bool CanSwitch => SetEnabled is not null;

    public bool CanRemove => SetRemoval is not null;

    /// <summary>False while the card already asks, and once the answer was yes.</summary>
    public bool CanAskToRemove => CanRemove && !IsConfirmingRemoval && !IsRemovalPending;

    public string? RepositoryTip => _repository?.ToString();

    /// <summary>True while what the user chose differs from what this Meerkat loaded.</summary>
    public bool NeedsRestart => IsRemovalPending || IsEnabled != _wasEnabled;

    /// <summary>What happens to the plugin when Meerkat starts the next time; null if nothing does.</summary>
    public string? RestartNote =>
        IsRemovalPending ? "Is removed when Meerkat restarts."
        : IsEnabled == _wasEnabled ? null
        : IsEnabled ? "Is switched on when Meerkat restarts."
        : "Is switched off when Meerkat restarts.";

    public string RemovalQuestion => $"Remove {Title}? Its folder is deleted when Meerkat restarts. What it stored in the settings stays.";

    partial void OnIsEnabledChanged(bool value) => SetEnabled?.Invoke(value);

    [RelayCommand]
    private void Settings() => ShowSettings?.Invoke();

    [RelayCommand]
    private void Folder() => OpenFolder?.Invoke(Directory);

    [RelayCommand]
    private void Repository()
    {
        if (_repository is not null)
        {
            OpenUrl?.Invoke(_repository);
        }
    }

    [RelayCommand]
    private void Log() => ShowLog?.Invoke();

    [RelayCommand]
    private void Remove() => IsConfirmingRemoval = CanRemove;

    [RelayCommand]
    private void CancelRemoval() => IsConfirmingRemoval = false;

    [RelayCommand]
    private void ConfirmRemoval()
    {
        IsConfirmingRemoval = false;
        if (SetRemoval is not null)
        {
            SetRemoval(true);
            IsRemovalPending = true;
        }
    }

    [RelayCommand]
    private void KeepPlugin()
    {
        if (SetRemoval is not null)
        {
            SetRemoval(false);
            IsRemovalPending = false;
        }
    }
}

/// <summary>
/// The settings of the shell. There is nothing to save: every change is stored and applied the moment
/// it is made, and what cannot be stored, like two hotkeys with the same combination, is said so instead.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private const string GeneralTitle = "General";
    private const string MachinesTitle = "Machines";
    private const string PluginsTitle = "Plugins";
    private const string AboutTitle = "About";

    private static readonly Uri RepositoryUrl = new("https://github.com/dominique-boerner/meerkat");
    private static readonly Uri ChangelogUrl = new("https://github.com/dominique-boerner/meerkat/blob/main/CHANGELOG.md");

    private readonly SettingsService _settings;
    private readonly IAutostart? _autostart;
    private readonly IReadOnlyList<WidgetHotkeyViewModel> _widgetHotkeys = [];

    // While the page fills itself in, nothing the user did has changed.
    private readonly bool _isLoading = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGeneralSelected), nameof(IsMachinesSelected), nameof(IsPluginsSelected), nameof(IsAboutSelected), nameof(FooterText), nameof(SelectedWidget), nameof(PageTitle))]
    private NavigationItem _selectedItem;

    [ObservableProperty]
    private string _togglePanelHotkey;

    [ObservableProperty]
    private string _toggleVisibilityHotkey;

    [ObservableProperty]
    private string _actionSearchHotkey;

    [ObservableProperty]
    private bool _showStatusBar;

    [ObservableProperty]
    private bool _dockPanel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpacityText))]
    private double _opacity;

    [ObservableProperty]
    private MonitorOption _selectedMonitor;

    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    private bool _hideFromScreenCapture;

    [ObservableProperty]
    private bool _checkForUpdatesAutomatically;

    [ObservableProperty]
    private bool _downloadUpdatesInBackground;

    [ObservableProperty]
    private ChannelOption _selectedChannel;

    /// <summary>A hotkey that Windows refused, as another program holds it.</summary>
    [ObservableProperty]
    private string? _hotkeyWarning;

    /// <summary>Why the last change was not stored; null once everything is stored again.</summary>
    [ObservableProperty]
    private string? _errorMessage;

    /// <param name="machines">The page on which the machines for all widgets are entered; null leaves it out.</param>
    public SettingsViewModel(
        SettingsService settings,
        IReadOnlyList<MonitorOption> monitors,
        IReadOnlyList<WidgetPageViewModel> widgets,
        UpdateViewModel update,
        MachinesPageViewModel? machines = null,
        IReadOnlyList<WidgetHotkeyViewModel>? widgetHotkeys = null,
        IAutostart? autostart = null,
        string? hotkeyWarning = null,
        IReadOnlyList<PluginViewModel>? plugins = null,
        bool canHideFromScreenCapture = true,
        ShortcutAssignment shortcutAssignment = ShortcutAssignment.ByApplication,
        bool canSwitchOffStatusBar = true)
    {
        CanHideFromScreenCapture = canHideFromScreenCapture;
        CanSwitchOffStatusBar = canSwitchOffStatusBar;
        HotkeyInfo = ShortcutTexts.Info(shortcutAssignment);
        Plugins = plugins ?? [];
        foreach (var plugin in Plugins)
        {
            plugin.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PluginViewModel.NeedsRestart))
                {
                    OnPropertyChanged(nameof(PluginsNeedRestart));
                }
            };
        }
        _settings = settings;
        _autostart = autostart;
        _widgetHotkeys = widgetHotkeys ?? [];
        Monitors = monitors;
        Widgets = widgets;
        Machines = machines;
        Update = update;

        // The shell has its pages, and each widget has its own. What plugins are there and what others
        // built is not a setting of one widget, so it has a page of the shell. So has what Meerkat says
        // about itself: its version and its updates, which is where a pending update is marked.
        NavigationItems.Add(new NavigationItem(GeneralTitle));
        if (machines is not null)
        {
            NavigationItems.Add(new NavigationItem(MachinesTitle));
        }

        NavigationItems.Add(new NavigationItem(PluginsTitle));
        NavigationItems.Add(new NavigationItem(AboutTitle, badge: update));
        foreach (var widget in widgets)
        {
            NavigationItems.Add(new NavigationItem(widget.Title, widget) { StartsGroup = ReferenceEquals(widget, widgets[0]) });
            widget.PropertyChanged += (_, _) => Apply();
        }

        foreach (var hotkey in _widgetHotkeys)
        {
            hotkey.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(WidgetHotkeyViewModel.Gesture))
                {
                    Apply();
                }
            };
        }

        var current = settings.Current;
        _togglePanelHotkey = ShortcutGesture.ToDisplayText(current.TogglePanelHotkey);
        _toggleVisibilityHotkey = ShortcutGesture.ToDisplayText(current.ToggleVisibilityHotkey);
        _actionSearchHotkey = ShortcutGesture.ToDisplayText(current.ActionSearchHotkey);
        _showStatusBar = current.ShowStatusBar;
        _dockPanel = current.DockPanel;
        _opacity = current.Opacity;
        _selectedMonitor = monitors.FirstOrDefault(option => option.DeviceName == current.Monitor) ?? monitors[0];
        _startWithWindows = autostart?.IsEnabled ?? false;
        _hideFromScreenCapture = current.HideFromScreenCapture;
        _checkForUpdatesAutomatically = current.Updates.CheckAutomatically;
        _downloadUpdatesInBackground = current.Updates.DownloadInBackground;
        _selectedChannel = Channels.First(option => option.Channel == current.Updates.Channel);
        _hotkeyWarning = hotkeyWarning;
        _selectedItem = NavigationItems[0];
        _selectedItem.IsSelected = true;
        UpdateHotkeyAvailability();
        _isLoading = false;
    }

    /// <summary>Raised after a change was stored, for the shell to act on it.</summary>
    public event EventHandler? Applied;

    /// <summary>Raised in addition when the change was about how updates are looked for.</summary>
    public event EventHandler? UpdateSettingsApplied;

    /// <summary>Releases the application's global hotkeys while the user records a new one.</summary>
    public Func<IDisposable>? SuspendHotkeys { get; init; }

    /// <summary>Opens the settings file in whatever the user edits such files with.</summary>
    public Action? OpenSettingsFile { get; init; }

    /// <summary>Opens the folder plugins are installed into.</summary>
    public Action? OpenPluginsFolder { get; init; }

    /// <summary>Opens a website in the browser; null leaves the links of the page about Meerkat out.</summary>
    public Action<Uri>? OpenUrl { get; init; }

    public bool CanOpenUrl => OpenUrl is not null;

    public ObservableCollection<NavigationItem> NavigationItems { get; } = [];

    public IReadOnlyList<PluginViewModel> Plugins { get; }

    /// <summary>The plugins others built, from the registry; null leaves them out.</summary>
    public PluginRegistryViewModel? Registry
    {
        get;
        init
        {
            field = value;
            if (value is not null)
            {
                value.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(PluginRegistryViewModel.NeedsRestart))
                    {
                        OnPropertyChanged(nameof(PluginsNeedRestart));
                    }
                };
            }
        }
    }

    public bool HasPlugins => Plugins.Count > 0;

    /// <summary>True while a plugin was switched, waits to be removed or was fetched: that only takes effect when Meerkat starts.</summary>
    public bool PluginsNeedRestart => Plugins.Any(plugin => plugin.NeedsRestart) || Registry?.NeedsRestart == true;

    /// <summary>Ends Meerkat and starts it again; null where that cannot be done.</summary>
    public Action? RestartApplication { get; init; }

    public bool CanRestart => RestartApplication is not null;

    public string PluginCount => Plugins.Count.ToString(CultureInfo.CurrentCulture);

    public string PluginSubtitle => "Add new widgets or extend the built-in ones.";

    public string PluginTrust => "Plugins run with your permissions. Only install plugins you trust.";

    /// <summary>What the foot of the window says while nothing stands in the way of storing.</summary>
    public string FooterText => IsPluginsSelected ? PluginTrust : "Changes are applied immediately";

    public string PluginInfo => "Plugins add widgets that are not part of Meerkat, or extend those that are. A plugin is a folder that is copied into the plugins folder; Meerkat finds it at its next start. Plugins can do whatever you can do on this computer, so only install those you trust.";

    public IReadOnlyList<MonitorOption> Monitors { get; }

    public IReadOnlyList<ChannelOption> Channels { get; } =
    [
        new(UpdateChannel.Stable, "Stable"),
        new(UpdateChannel.Prerelease, "Pre-release"),
    ];

    public IReadOnlyList<WidgetPageViewModel> Widgets { get; }

    public IReadOnlyList<WidgetHotkeyViewModel> WidgetHotkeys => _widgetHotkeys;

    public MachinesPageViewModel? Machines { get; }

    public UpdateViewModel Update { get; }

    public bool CanStartWithWindows => _autostart is not null;

    /// <summary>False on a Windows that cannot leave a window out of what is captured.</summary>
    public bool CanHideFromScreenCapture { get; }

    /// <summary>False where the system shows no notifications, which is what stands in for the bar.</summary>
    public bool CanSwitchOffStatusBar { get; }

    public bool IsGeneralSelected => SelectedItem.Title == GeneralTitle && SelectedItem.Widget is null;

    public bool IsMachinesSelected => SelectedItem.Title == MachinesTitle && SelectedItem.Widget is null;

    public bool IsPluginsSelected => SelectedItem.Title == PluginsTitle && SelectedItem.Widget is null;

    public bool IsAboutSelected => SelectedItem.Title == AboutTitle && SelectedItem.Widget is null;

    /// <summary>The widget whose page is shown; null on the pages of the shell.</summary>
    public WidgetPageViewModel? SelectedWidget => SelectedItem.Widget;

    public string PageTitle => SelectedItem.Title;

    public string OpacityText => $"{Math.Round(Opacity * 100).ToString(CultureInfo.CurrentCulture)} %";

    /// <summary>How the keys are changed, which differs with who decides about them.</summary>
    public string HotkeyInfo { get; }

    public string MonitorInfo => "Status bar and panel appear on this monitor. To move the status bar, drag it by the handle at its end; its place is remembered relative to the screen, so it fits every monitor.";

    public string DockPanelInfo => "The panel sits against the side of the screen its status bar is on, and against the top or the bottom, with no gap around it. Set the height of the panel to the whole screen by dragging its corner as far as it goes. A status bar in the middle of the screen still opens its panel with a gap, as there is no side to sit against.";

    public string StatusBarInfo => "Without the status bar, nothing of Meerkat is in view until you ask for it: open the panel with its hotkey or from the tray icon. The widgets go on checking, and what would appear as a new card below the bar is told by a notification instead. To pause Meerkat, hide it.";

    public string AutostartInfo => "Starts Meerkat when you sign in. If you move Meerkat afterwards, switch this off and on again.";

    public string ScreenCaptureInfo => "Others do not see Meerkat when you share your screen or record it: not the status bar, the panel or any other of its windows. You go on seeing all of it. Your own screenshots leave Meerkat out as well while this is on.";

    public string SettingsFileInfo => "Opens the file all settings are kept in. A few values are only found there, such as exact intervals. Meerkat takes over what you save in it right away.";

    /// <summary>Shows the page of a widget, as when the widget itself asks for its settings.</summary>
    public void SelectWidget(string widgetId)
    {
        if (NavigationItems.FirstOrDefault(item => item.Widget?.Id == widgetId) is { } item)
        {
            SelectedItem = item;
        }
    }

    /// <summary>Shows the page of the machines, as when a widget sends the user there to enter one.</summary>
    public void SelectMachines()
    {
        if (NavigationItems.FirstOrDefault(item => item.Title == MachinesTitle && item.Widget is null) is { } item)
        {
            SelectedItem = item;
        }
    }

    /// <summary>Shows the page of the plugins.</summary>
    public void SelectPlugins() => SelectedItem = NavigationItems.First(item => item.Title == PluginsTitle && item.Widget is null);

    /// <summary>Shows the page about Meerkat, which is where its updates are.</summary>
    public void SelectAbout() => SelectedItem = NavigationItems.First(item => item.Title == AboutTitle && item.Widget is null);

    [RelayCommand]
    private void OpenRepository() => OpenUrl?.Invoke(RepositoryUrl);

    [RelayCommand]
    private void OpenChangelog() => OpenUrl?.Invoke(ChangelogUrl);

    [RelayCommand]
    private void Restart() => RestartApplication?.Invoke();

    [RelayCommand]
    private void OpenFile() => OpenSettingsFile?.Invoke();

    [RelayCommand]
    private void OpenPlugins() => OpenPluginsFolder?.Invoke();

    partial void OnSelectedItemChanged(NavigationItem? oldValue, NavigationItem newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        newValue.IsSelected = true;
    }

    partial void OnTogglePanelHotkeyChanged(string value) => Apply();

    partial void OnToggleVisibilityHotkeyChanged(string value) => Apply();

    partial void OnActionSearchHotkeyChanged(string value) => Apply();

    partial void OnShowStatusBarChanged(bool value) => Apply();

    partial void OnDockPanelChanged(bool value) => Apply();

    partial void OnOpacityChanged(double value) => Apply();

    partial void OnSelectedMonitorChanged(MonitorOption value) => Apply();

    partial void OnStartWithWindowsChanged(bool value) => Apply();

    partial void OnHideFromScreenCaptureChanged(bool value) => Apply();

    partial void OnCheckForUpdatesAutomaticallyChanged(bool value) => Apply(updates: true);

    partial void OnDownloadUpdatesInBackgroundChanged(bool value) => Apply(updates: true);

    partial void OnSelectedChannelChanged(ChannelOption value) => Apply(updates: true);

    /// <summary>A widget that is switched off answers no hotkeys, so there is none to set for it.</summary>
    private void UpdateHotkeyAvailability()
    {
        foreach (var hotkey in _widgetHotkeys)
        {
            hotkey.IsAvailable = hotkey.WidgetId is null || Widgets.FirstOrDefault(widget => widget.Id == hotkey.WidgetId) is not { IsEnabled: false };
        }
    }

    /// <summary>Stores everything as it stands now, unless something stands in the way.</summary>
    private void Apply(bool updates = false)
    {
        if (_isLoading)
        {
            return;
        }

        UpdateHotkeyAvailability();
        if (!ShortcutGesture.TryParse(TogglePanelHotkey, out var togglePanel)
            || !ShortcutGesture.TryParse(ToggleVisibilityHotkey, out var toggleVisibility)
            || !ShortcutGesture.TryParse(ActionSearchHotkey, out var actionSearch))
        {
            ErrorMessage = "Not stored: hotkeys need at least one modifier and a key, e.g. Ctrl+Alt+O.";
            return;
        }

        var gestures = new List<ShortcutGesture> { togglePanel, toggleVisibility, actionSearch };
        foreach (var hotkey in _widgetHotkeys)
        {
            if (!ShortcutGesture.TryParse(hotkey.Gesture, out var gesture))
            {
                ErrorMessage = "Not stored: hotkeys need at least one modifier and a key, e.g. Ctrl+Alt+O.";
                return;
            }

            gestures.Add(gesture);
        }

        if (gestures.Distinct().Count() != gestures.Count)
        {
            ErrorMessage = "Not stored: every hotkey needs its own combination.";
            return;
        }

        try
        {
            var current = _settings.Current;
            current.TogglePanelHotkey = togglePanel.ToString();
            current.ToggleVisibilityHotkey = toggleVisibility.ToString();
            current.ActionSearchHotkey = actionSearch.ToString();
            foreach (var hotkey in _widgetHotkeys)
            {
                current.WidgetHotkeys[hotkey.SettingsKey] = ShortcutGesture.ToDisplayText(hotkey.Gesture);
            }

            current.ShowStatusBar = ShowStatusBar;
            current.DockPanel = DockPanel;
            current.Opacity = Opacity;
            current.HideFromScreenCapture = HideFromScreenCapture;
            current.Monitor = SelectedMonitor.DeviceName;
            current.DisabledWidgets = AbsentWidgets.KeepChosen(
                current.DisabledWidgets,
                [.. Widgets.Select(widget => widget.Id)],
                Widgets.Where(widget => !widget.IsEnabled).Select(widget => widget.Id));
            current.Updates.CheckAutomatically = CheckForUpdatesAutomatically;
            current.Updates.DownloadInBackground = DownloadUpdatesInBackground;
            current.Updates.Channel = SelectedChannel.Channel;
            _settings.Save();

            // Only touched when changed: the entry may belong to another copy of Meerkat.
            if (_autostart is not null && _autostart.IsEnabled != StartWithWindows)
            {
                _autostart.SetEnabled(StartWithWindows);
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Not stored: {exception.Message}";
            return;
        }

        ErrorMessage = null;
        Applied?.Invoke(this, EventArgs.Empty);
        if (updates)
        {
            UpdateSettingsApplied?.Invoke(this, EventArgs.Empty);
        }
    }
}

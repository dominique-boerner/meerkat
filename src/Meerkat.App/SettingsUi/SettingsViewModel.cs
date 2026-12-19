using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.Platform;
using Meerkat.Platform.Plugins;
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

    /// <summary>What the page is for, in a line below its title; null says nothing.</summary>
    public string? Subtitle { get; init; }

    /// <summary>The plugin that added the widget, for what the foot of its page says and offers; null for a widget of Meerkat.</summary>
    public PluginViewModel? Plugin { get; init; }

    /// <summary>Whether the widget would have its page in full screen; the switch is marked where the user chose otherwise.</summary>
    public bool PrefersFullScreen { get; init; }

    /// <summary>Whether the panel fills the screen while the page of the widget is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFullScreenChanged))]
    private bool _isFullScreen;

    public bool IsFullScreenChanged => IsFullScreen != PrefersFullScreen;

    public string FullScreenInfo => PrefersFullScreen
        ? "The widget suggests it. While its page is shown, the panel fills the screen apart from the taskbar."
        : "While its page is shown, the panel fills the screen apart from the taskbar.";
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

    /// <summary>How many of what the page lists there are, such as machines; null says nothing.</summary>
    [ObservableProperty]
    private string? _count;

    /// <summary>Marks the entry while an update is pending.</summary>
    public UpdateViewModel? Badge { get; } = badge;

    /// <summary>
    /// The heading above the entry, for the first of its kind: what Meerkat brings and what plugins
    /// added are told apart, since only the latter is someone else's code. Null for all other entries.
    /// </summary>
    public string? Group { get; init; }

    public bool StartsGroup => Group is not null;

    public bool IsWidget => Widget is not null;
}

/// <summary>The hotkeys of the widgets of one origin, as the page of the shortcuts lists them.</summary>
public sealed class WidgetHotkeyGroup : ObservableObject
{
    public WidgetHotkeyGroup(string title, IReadOnlyList<WidgetHotkeyViewModel> hotkeys)
    {
        Title = title;
        Hotkeys = hotkeys;
        foreach (var hotkey in hotkeys)
        {
            hotkey.PropertyChanged += (_, _) => OnPropertyChanged(nameof(HasHotkeys));
        }
    }

    public string Title { get; }

    public IReadOnlyList<WidgetHotkeyViewModel> Hotkeys { get; }

    /// <summary>False while every widget of the group is off: a heading above an empty card says nothing.</summary>
    public bool HasHotkeys => Hotkeys.Any(hotkey => hotkey.IsAvailable);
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

/// <summary>Stands behind the words of a row for the link that belongs to them.</summary>
public sealed class PluginAbilityToggle
{
    public static PluginAbilityToggle Instance { get; } = new();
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
    /// <param name="found">What Meerkat found in the code of the plugin; null where nobody looked.</param>
    public PluginViewModel(PluginInfo plugin, IReadOnlyList<string>? extensions = null, PluginDescription? listed = null, PluginFindings? found = null)
    {
        var description = plugin.Description ?? listed;

        // What the author declared is said by the file the plugin brings. That file may leave it out, and the
        // entry of the list, which the question before the installation showed, says it then.
        AbilityReport = found is null ? [] : PluginAbilityLine.Of(found, plugin.Description?.Capabilities ?? listed?.Capabilities);
        Abilities = [.. AbilityReport.Where(ability => ability.IsFound)];
        SensitiveAbilities = [.. Abilities.Where(ability => ability.IsSensitive)];
        QuietAbilities = [.. Abilities.Where(ability => !ability.IsSensitive)];
        SensitiveReport = [.. AbilityReport.Where(ability => ability.IsSensitive)];
        QuietReport = [.. AbilityReport.Where(ability => !ability.IsSensitive)];
        IsUnchecked = found is { WasRead: false };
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

    /// <summary>What Meerkat found in the code of the plugin that it can do, the sensitive first.</summary>
    public IReadOnlyList<PluginAbilityLine> Abilities { get; }

    /// <summary>What reaches for sign-ins, machines, the system or what the user wrote: what the row of the plugin names.</summary>
    public IReadOnlyList<PluginAbilityLine> SensitiveAbilities { get; }

    /// <summary>What nearly every plugin does: only counted in the row, and named in what Meerkat found.</summary>
    public IReadOnlyList<PluginAbilityLine> QuietAbilities { get; }

    /// <summary>
    /// What the table of what Meerkat found lists: what was found, each with the sentence of the author,
    /// and what the author declared and Meerkat did not find. The words of the row, their count and the
    /// full list go by <see cref="Abilities"/>, which is what was found and no more.
    /// </summary>
    public IReadOnlyList<PluginAbilityLine> AbilityReport { get; }

    /// <summary>The lines of the table that need trust, with what was declared and not found.</summary>
    public IReadOnlyList<PluginAbilityLine> SensitiveReport { get; }

    /// <summary>The lines of the table that are common, with what was declared and not found.</summary>
    public IReadOnlyList<PluginAbilityLine> QuietReport { get; }

    public bool HasSensitiveReport => SensitiveReport.Count > 0;

    public bool HasQuietReport => QuietReport.Count > 0;

    /// <summary>What the row names, and behind it the link that folds away what Meerkat found.</summary>
    public IReadOnlyList<object> AbilityChips => [.. SensitiveAbilities, PluginAbilityToggle.Instance];

    /// <summary>True for a plugin whose code could not be read, which is not one in which nothing was found.</summary>
    public bool IsUnchecked { get; }

    public bool HasAbilities => Abilities.Count > 0;

    /// <summary>
    /// The link below the words; once they are unfolded it stands behind them. A plugin without words,
    /// which only its page shows, has nothing to stand behind: there the link stays below and reads "Hide".
    /// </summary>
    public bool OffersAbilityDetails => AbilityReport.Count > 0 && (!ShowsAbilityDetails || !HasSensitiveAbilities);

    public bool HasSensitiveAbilities => SensitiveAbilities.Count > 0;

    public bool HasQuietAbilities => QuietAbilities.Count > 0;

    /// <summary>The row says something only where there is something to weigh: nothing sensitive is nothing to report.</summary>
    public bool ShowsAbilities => IsUnchecked || HasSensitiveAbilities;

    /// <summary>
    /// True where the page of the plugin has something to say about its code: the words of the row, or
    /// for a plugin in which nothing needs trust the link to what Meerkat found alone.
    /// </summary>
    public bool HasAbilityReport => IsUnchecked || AbilityReport.Count > 0;

    /// <summary>
    /// True while all the plugin can do and what told Meerkat so is spelled out. The row and the page
    /// of the plugin share it: what is unfolded in the one is unfolded in the other.
    /// </summary>
    public bool ShowsAbilityDetails { get; private set; }

    public string AbilityDetailsText =>
        ShowsAbilityDetails ? "Hide"
        : HasSensitiveAbilities && HasQuietAbilities ? $"+ {QuietAbilities.Count} more · What Meerkat found"
        : "What Meerkat found";

    /// <summary>Stands below what Meerkat found, and says what the list is and is not.</summary>
    public string AbilitiesNote =>
        (Version is null ? "Found in its code." : $"Found in the code of {Version}.") + " Plugins run with your rights; this list is what Meerkat could see.";

    /// <summary>All that was found, type by type and member by member, for the clipboard.</summary>
    public string AbilitiesFullList =>
        string.Join(Environment.NewLine + Environment.NewLine, new[] { $"{Identity}: what Meerkat found in its code" }.Concat(Abilities.Select(ability => ability.Full)));

    /// <summary>True for a plugin the user did not install: it can be switched off, not removed.</summary>
    public bool IsIncluded => !CanRemove;

    public bool CanShowSettings => ShowSettings is not null;

    /// <summary>What the row says below the name: what the plugin does, or else what it added.</summary>
    public string? Line => Summary ?? Adds;

    /// <summary>
    /// A plugin that simply works needs no word for how it does, and one that is off has its switch
    /// and a row that stands back.
    /// </summary>
    public bool ShowsState => !IsOff && (!IsLoaded || HasProblem);

    /// <summary>
    /// What can be done with the plugin stands at the foot of its row, which every plugin the user
    /// installed has; one that came with Meerkat has it only without a page of its own, or with a problem.
    /// </summary>
    public bool ShowsLinks => CanRemove || !CanShowSettings || HasProblem;

    /// <summary>The name of its folder and its version, as the foot of its page names the plugin.</summary>
    public string Identity => Version is null ? Name : $"{Name} · {Version}";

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
    private void ToggleAbilities()
    {
        ShowsAbilityDetails = !ShowsAbilityDetails;
        OnPropertyChanged(nameof(ShowsAbilityDetails));
        OnPropertyChanged(nameof(OffersAbilityDetails));
        OnPropertyChanged(nameof(AbilityDetailsText));
    }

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
/// The settings of a page that few change. They are folded away, so the fold says how many there are
/// and how many of them differ from what Meerkat starts with: what is out of sight is not forgotten.
/// </summary>
/// <param name="changed">Says which of the settings differ from their default right now.</param>
/// <param name="reset">Sets all of them back to their default.</param>
public sealed partial class AdvancedSettingsViewModel(Func<IReadOnlyList<bool>> changed, Action reset) : ObservableObject
{
    [ObservableProperty]
    private bool _isOpen;

    public string CountText => $"({changed().Count.ToString(CultureInfo.CurrentCulture)})";

    /// <summary>Null while every setting is at its default.</summary>
    public string? ChangedText => changed().Count(isChanged => isChanged) is > 0 and var count
        ? $"{count.ToString(CultureInfo.CurrentCulture)} changed"
        : null;

    /// <summary>Says anew how many settings there are and how many were changed; a page may leave some out for a while.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(ChangedText));
    }

    [RelayCommand]
    private void Reset() => reset();
}

/// <summary>
/// The settings of the shell. There is nothing to save: every change is stored and applied the moment
/// it is made, and what cannot be stored, like two hotkeys with the same combination, is said so instead.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private const string GeneralTitle = "General";
    private const string MachinesTitle = "Machines";
    private const string AccountsTitle = "Accounts";
    private const string ShortcutsTitle = "Shortcuts";
    private const string PluginsTitle = "Plugins";
    private const string AboutTitle = "About";
    private const string WidgetsGroup = "WIDGETS";
    private const string PluginsGroup = "PLUGINS";

    // Its example is named as the fields name their combinations, which a Mac does with other names.
    private static readonly string IncompleteHotkey =
        $"Not stored: hotkeys need at least one modifier and a key, e.g. {ShortcutGesture.ToDisplayText("Ctrl+Alt+O")}.";

    private static readonly Uri RepositoryUrl = new("https://github.com/dominique-boerner/meerkat");
    private static readonly Uri ChangelogUrl = new("https://github.com/dominique-boerner/meerkat/blob/main/CHANGELOG.md");
    private static readonly Uri ReportUrl = new("https://github.com/dominique-boerner/meerkat/issues/new/choose");
    private static readonly OverlaySettings Defaults = new();

    private readonly SettingsService _settings;
    private readonly IAutostart? _autostart;
    private readonly IReadOnlyList<WidgetHotkeyViewModel> _widgetHotkeys = [];

    // While the page fills itself in, nothing the user did has changed.
    private readonly bool _isLoading = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGeneralSelected), nameof(IsMachinesSelected), nameof(IsAccountsSelected), nameof(IsShortcutsSelected), nameof(IsPluginsSelected), nameof(IsAboutSelected), nameof(SelectedWidget), nameof(PageTitle), nameof(PageSubtitle))]
    private NavigationItem _selectedItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutSummary))]
    private string _togglePanelHotkey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutSummary))]
    private string _toggleVisibilityHotkey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutSummary))]
    private string _actionSearchHotkey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShowStatusBarChanged))]
    private bool _showStatusBar;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAlwaysShowAllSourcesChanged))]
    private bool _alwaysShowAllSources;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsKeepDistanceFromScreenEdgesChanged))]
    private bool _keepDistanceFromScreenEdges;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPanelFullHeightChanged))]
    private bool _panelFullHeight;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLookSystem), nameof(IsLookDark), nameof(IsLookLight))]
    private Look _look;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpacityText), nameof(IsOpacityChanged))]
    private double _opacity;

    [ObservableProperty]
    private MonitorOption _selectedMonitor;

    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    private bool _hideFromScreenCapture;

    [ObservableProperty]
    private bool _alwaysOnTop;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckForUpdatesAutomaticallyChanged))]
    private bool _checkForUpdatesAutomatically;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDownloadUpdatesInBackgroundChanged))]
    private bool _downloadUpdatesInBackground;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStableChannel), nameof(IsPrereleaseChannel))]
    private ChannelOption _selectedChannel;

    /// <summary>A hotkey that Windows refused, as another program holds it.</summary>
    [ObservableProperty]
    private string? _hotkeyWarning;

    /// <summary>Why the last change was not stored; null once everything is stored again.</summary>
    [ObservableProperty]
    private string? _errorMessage;

    /// <param name="machines">The page on which the machines for all widgets are entered; null leaves it out.</param>
    /// <param name="accounts">The page on which access tokens are entered once for everything that needs one; null leaves it out.</param>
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
        bool canSwitchOffStatusBar = true,
        AccountsPageViewModel? accounts = null)
    {
        CanHideFromScreenCapture = canHideFromScreenCapture;
        CanSwitchOffStatusBar = canSwitchOffStatusBar;
        HotkeyInfo = ShortcutTexts.Info(shortcutAssignment);
        ShortcutsSubtitle = ShortcutTexts.Subtitle(shortcutAssignment);
        GeneralAdvanced = new AdvancedSettingsViewModel(
            () => CanSwitchOffStatusBar
                ? [IsOpacityChanged, IsAlwaysShowAllSourcesChanged, IsKeepDistanceFromScreenEdgesChanged, IsPanelFullHeightChanged, IsShowStatusBarChanged]
                : [IsOpacityChanged, IsAlwaysShowAllSourcesChanged, IsKeepDistanceFromScreenEdgesChanged, IsPanelFullHeightChanged],
            () =>
            {
                Opacity = Defaults.Opacity;
                AlwaysShowAllSources = Defaults.AlwaysShowAllSources;
                KeepDistanceFromScreenEdges = Defaults.KeepDistanceFromScreenEdges;
                PanelFullHeight = Defaults.PanelFullHeight;

                // What cannot be set here is not changed from here either.
                if (CanSwitchOffStatusBar)
                {
                    ShowStatusBar = Defaults.ShowStatusBar;
                }
            });
        UpdateAdvanced = new AdvancedSettingsViewModel(
            () => [IsCheckForUpdatesAutomaticallyChanged, IsDownloadUpdatesInBackgroundChanged],
            () =>
            {
                CheckForUpdatesAutomatically = Defaults.Updates.CheckAutomatically;
                DownloadUpdatesInBackground = Defaults.Updates.DownloadInBackground;
            });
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
        Accounts = accounts;
        Update = update;

        // The shell has its pages, and each widget has its own. What plugins are there and what others
        // built is not a setting of one widget, so it has a page of the shell. So has what Meerkat says
        // about itself: its version and its updates, which is where a pending update is marked. The
        // shortcuts have one as well, as they come from the shell and from the widgets alike.
        NavigationItems.Add(new NavigationItem(GeneralTitle));
        if (machines is not null)
        {
            var entry = new NavigationItem(MachinesTitle) { Count = CountOf(machines.Machines.Count) };
            machines.Machines.CollectionChanged += (_, _) => entry.Count = CountOf(machines.Machines.Count);
            NavigationItems.Add(entry);
        }

        if (accounts is not null)
        {
            var entry = new NavigationItem(AccountsTitle) { Count = CountOf(accounts.Accounts.Count) };
            accounts.Accounts.CollectionChanged += (_, _) => entry.Count = CountOf(accounts.Accounts.Count);
            NavigationItems.Add(entry);
        }

        NavigationItems.Add(new NavigationItem(ShortcutsTitle));
        NavigationItems.Add(new NavigationItem(PluginsTitle) { Count = CountOf(Plugins.Count) });
        NavigationItems.Add(new NavigationItem(AboutTitle, badge: update));
        var ownWidgets = widgets.Where(widget => !widget.IsFromPlugin).ToList();
        var pluginWidgets = widgets.Where(widget => widget.IsFromPlugin).ToList();
        foreach (var (group, members) in new[] { (WidgetsGroup, ownWidgets), (PluginsGroup, pluginWidgets) })
        {
            foreach (var widget in members)
            {
                NavigationItems.Add(new NavigationItem(widget.Title, widget) { Group = ReferenceEquals(widget, members[0]) ? group : null });
            }
        }

        foreach (var widget in widgets)
        {
            widget.PropertyChanged += (_, _) => Apply();
        }

        var fromPlugins = pluginWidgets.Select(widget => widget.Id).ToHashSet(StringComparer.Ordinal);
        bool IsOfPlugin(WidgetHotkeyViewModel hotkey) => hotkey.WidgetId is { } id && fromPlugins.Contains(id);
        HotkeyGroups =
        [
            new WidgetHotkeyGroup("FROM WIDGETS", [.. _widgetHotkeys.Where(hotkey => !IsOfPlugin(hotkey))]),
            new WidgetHotkeyGroup("FROM PLUGINS", [.. _widgetHotkeys.Where(IsOfPlugin)]),
        ];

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
        _togglePanelHotkey = ShortcutGesture.Normalize(current.TogglePanelHotkey);
        _toggleVisibilityHotkey = ShortcutGesture.Normalize(current.ToggleVisibilityHotkey);
        _actionSearchHotkey = ShortcutGesture.Normalize(current.ActionSearchHotkey);
        _showStatusBar = current.ShowStatusBar;
        _alwaysShowAllSources = current.AlwaysShowAllSources;
        _keepDistanceFromScreenEdges = current.KeepDistanceFromScreenEdges;
        _panelFullHeight = current.PanelFullHeight;
        _look = current.Look;
        _opacity = current.Opacity;
        _selectedMonitor = monitors.FirstOrDefault(option => option.DeviceName == current.Monitor) ?? monitors[0];
        _startWithWindows = autostart?.IsEnabled ?? false;
        _hideFromScreenCapture = current.HideFromScreenCapture;
        _alwaysOnTop = current.AlwaysOnTop;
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

    /// <summary>Opens the file Meerkat writes what went wrong into; null leaves the link to it out.</summary>
    public Action? OpenLog { get; init; }

    public bool CanOpenLog => OpenLog is not null;

    /// <summary>What a report of a problem should name: the version, the system and the runtime.</summary>
    public string VersionLine =>
        $"{Update.InstalledVersion} · {System.Runtime.InteropServices.RuntimeInformation.OSDescription} · .NET {Environment.Version}";

    /// <summary>The settings of the shell that few change: how the status bar looks, and whether it shows.</summary>
    public AdvancedSettingsViewModel GeneralAdvanced { get; }

    /// <summary>The settings of the updates that few change.</summary>
    public AdvancedSettingsViewModel UpdateAdvanced { get; }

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

    public string PluginSubtitle => "Choose what Meerkat watches, or add more. Plugins run with your permissions.";

    public string PluginInfo => "Plugins add widgets that are not part of Meerkat, or extend those that are. Meerkat reads from the code of a plugin, without running it, what it can reach for, and names what is to be weighed in its row; what a plugin reaches through reflection is not seen. A plugin is a folder that is copied into the plugins folder; Meerkat finds it at its next start. Plugins can do whatever you can do on this computer, so only install those you trust.";

    public IReadOnlyList<MonitorOption> Monitors { get; }

    public IReadOnlyList<ChannelOption> Channels { get; } =
    [
        new(UpdateChannel.Stable, "Stable"),
        new(UpdateChannel.Prerelease, "Pre-release"),
    ];

    public IReadOnlyList<WidgetPageViewModel> Widgets { get; }

    public IReadOnlyList<WidgetHotkeyViewModel> WidgetHotkeys => _widgetHotkeys;

    public MachinesPageViewModel? Machines { get; }

    public AccountsPageViewModel? Accounts { get; }

    public UpdateViewModel Update { get; }

    public bool CanStartWithWindows => _autostart is not null;

    /// <summary>False on a Windows that cannot leave a window out of what is captured.</summary>
    public bool CanHideFromScreenCapture { get; }

    /// <summary>False where the system shows no notifications, which is what stands in for the bar.</summary>
    public bool CanSwitchOffStatusBar { get; }

    public bool IsGeneralSelected => SelectedItem.Title == GeneralTitle && SelectedItem.Widget is null;

    public bool IsMachinesSelected => SelectedItem.Title == MachinesTitle && SelectedItem.Widget is null;

    public bool IsAccountsSelected => SelectedItem.Title == AccountsTitle && SelectedItem.Widget is null;

    public bool IsShortcutsSelected => SelectedItem.Title == ShortcutsTitle && SelectedItem.Widget is null;

    public bool IsPluginsSelected => SelectedItem.Title == PluginsTitle && SelectedItem.Widget is null;

    public bool IsAboutSelected => SelectedItem.Title == AboutTitle && SelectedItem.Widget is null;

    /// <summary>The widget whose page is shown; null on the pages of the shell.</summary>
    public WidgetPageViewModel? SelectedWidget => SelectedItem.Widget;

    public string PageTitle => SelectedItem.Title;

    /// <summary>What the page is for, in a line below its title; null for a widget that says nothing about itself.</summary>
    public string? PageSubtitle =>
        IsGeneralSelected ? "How Meerkat starts and stays out of your way."
        : IsMachinesSelected ? "Servers Meerkat connects to over SSH. Docker and Server use them."
        : IsAccountsSelected ? "Sign-in details, entered once. Widgets and plugins only ask which account to use."
        : IsShortcutsSelected ? ShortcutsSubtitle
        : IsPluginsSelected ? PluginSubtitle
        : IsAboutSelected ? "Your version, updates and where to get help."
        : SelectedWidget?.Subtitle;

    /// <summary>How the shortcuts are changed, which differs with who decides about the keys.</summary>
    public string ShortcutsSubtitle { get; }

    /// <summary>The shortcuts of the shell in a line, for the page that only leads to them.</summary>
    public string ShortcutSummary => string.Join(
        "  ·  ",
        new[] { TogglePanelHotkey, ActionSearchHotkey, ToggleVisibilityHotkey }.Select(ShortcutGesture.ToDisplayText));

    /// <summary>The hotkeys of the widgets, those of Meerkat apart from those plugins added.</summary>
    public IReadOnlyList<WidgetHotkeyGroup> HotkeyGroups { get; } = [];

    public bool IsOpacityChanged => Math.Abs(Opacity - Defaults.Opacity) >= 0.005;

    public bool IsShowStatusBarChanged => ShowStatusBar != Defaults.ShowStatusBar;

    public bool IsAlwaysShowAllSourcesChanged => AlwaysShowAllSources != Defaults.AlwaysShowAllSources;

    public bool IsKeepDistanceFromScreenEdgesChanged => KeepDistanceFromScreenEdges != Defaults.KeepDistanceFromScreenEdges;

    public bool IsPanelFullHeightChanged => PanelFullHeight != Defaults.PanelFullHeight;

    public bool IsCheckForUpdatesAutomaticallyChanged => CheckForUpdatesAutomatically != Defaults.Updates.CheckAutomatically;

    public bool IsDownloadUpdatesInBackgroundChanged => DownloadUpdatesInBackground != Defaults.Updates.DownloadInBackground;

    /// <summary>The look as the three choices the page shows side by side.</summary>
    public bool IsLookSystem
    {
        get => Look == Look.System;
        set => Choose(value, Look.System, look => Look = look);
    }

    public bool IsLookDark
    {
        get => Look == Look.Dark;
        set => Choose(value, Look.Dark, look => Look = look);
    }

    public bool IsLookLight
    {
        get => Look == Look.Light;
        set => Choose(value, Look.Light, look => Look = look);
    }

    /// <summary>The channel as the two choices the page shows side by side.</summary>
    public bool IsStableChannel
    {
        get => SelectedChannel.Channel == UpdateChannel.Stable;
        set => ChooseChannel(value, UpdateChannel.Stable);
    }

    public bool IsPrereleaseChannel
    {
        get => SelectedChannel.Channel == UpdateChannel.Prerelease;
        set => ChooseChannel(value, UpdateChannel.Prerelease);
    }

    public string OpacityText => $"{Math.Round(Opacity * 100).ToString(CultureInfo.CurrentCulture)} %";

    /// <summary>How the keys are changed, which differs with who decides about them.</summary>
    public string HotkeyInfo { get; }

    public string MonitorInfo => "Status bar and panel appear here. To move the bar, drag it by the handle at its end, also onto another monitor.";

    public string StatusBarInfo =>
        $"Off: Meerkat only appears on its shortcuts and from {(OperatingSystem.IsMacOS() ? "its icon in the menu bar" : "the tray icon")}, and tells problems by a notification.";

    public string AllSourcesInfo => "Off: the status bar names only what is not fine and counts the rest, and shows everything while the pointer is on it.";

    public string ScreenEdgesInfo => "Off: the status bar and the panel go right up to the edge of the screen, and a panel in full screen covers all of it apart from the taskbar.";

    public string PanelFullHeightInfo => "On: the panel reaches from the top of the screen to the bottom, apart from the taskbar, and dragging its corner changes only its width.";

    public string AutostartInfo => "If you move Meerkat afterwards, switch this off and on again.";

    public string AlwaysOnTopInfo => "Off: other windows can cover the status bar and the panel. The pin on the bar is the same switch.";

    public string ScreenCaptureInfo => "You still see it. Calls, recordings and your own screenshots don't.";

    public string OpacityInfo => "Lower lets what is behind the status bar shine through. The panel is always opaque.";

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

    /// <summary>Shows the page of the accounts.</summary>
    public void SelectAccounts()
    {
        // Who uses an account may have changed on another page since this one was filled.
        Accounts?.Refresh();
        if (NavigationItems.FirstOrDefault(item => item.Title == AccountsTitle && item.Widget is null) is { } item)
        {
            SelectedItem = item;
        }
    }

    /// <summary>Shows the page of the accounts with one of them open, for its secret to be entered again.</summary>
    public void SelectAccount(string accountId)
    {
        SelectAccounts();
        Accounts?.Accounts.FirstOrDefault(account => account.Id == accountId)?.EnterAgain();
    }

    /// <summary>Shows the page of the shortcuts.</summary>
    public void SelectShortcuts() => SelectedItem = NavigationItems.First(item => item.Title == ShortcutsTitle && item.Widget is null);

    /// <summary>Shows the page of the plugins.</summary>
    public void SelectPlugins() => SelectedItem = NavigationItems.First(item => item.Title == PluginsTitle && item.Widget is null);

    /// <summary>Shows the page about Meerkat, which is where its updates are.</summary>
    public void SelectAbout() => SelectedItem = NavigationItems.First(item => item.Title == AboutTitle && item.Widget is null);

    [RelayCommand]
    private void OpenRepository() => OpenUrl?.Invoke(RepositoryUrl);

    [RelayCommand]
    private void OpenChangelog() => OpenUrl?.Invoke(ChangelogUrl);

    [RelayCommand]
    private void ReportProblem() => OpenUrl?.Invoke(ReportUrl);

    [RelayCommand]
    private void ShowLog() => OpenLog?.Invoke();

    [RelayCommand]
    private void ShowShortcuts() => SelectShortcuts();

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

    partial void OnAlwaysShowAllSourcesChanged(bool value) => Apply();

    partial void OnKeepDistanceFromScreenEdgesChanged(bool value) => Apply();

    partial void OnPanelFullHeightChanged(bool value) => Apply();

    partial void OnLookChanged(Look value) => Apply();

    partial void OnOpacityChanged(double value) => Apply();

    partial void OnSelectedMonitorChanged(MonitorOption value) => Apply();

    partial void OnStartWithWindowsChanged(bool value) => Apply();

    partial void OnHideFromScreenCaptureChanged(bool value) => Apply();

    partial void OnAlwaysOnTopChanged(bool value) => Apply();

    partial void OnCheckForUpdatesAutomaticallyChanged(bool value) => Apply(updates: true);

    partial void OnDownloadUpdatesInBackgroundChanged(bool value) => Apply(updates: true);

    partial void OnSelectedChannelChanged(ChannelOption value) => Apply(updates: true);

    private static string? CountOf(int count) => count > 0 ? count.ToString(CultureInfo.CurrentCulture) : null;

    // A button that is let go of says nothing: the one that was pressed instead does.
    private static void Choose(bool isChosen, Look look, Action<Look> set)
    {
        if (isChosen)
        {
            set(look);
        }
    }

    // The choice that is left says so too; only the one that is taken counts.
    private void ChooseChannel(bool isChosen, UpdateChannel channel)
    {
        if (isChosen && SelectedChannel.Channel != channel)
        {
            SelectedChannel = Channels.First(option => option.Channel == channel);
        }
    }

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
        GeneralAdvanced.Refresh();
        UpdateAdvanced.Refresh();
        if (!ShortcutGesture.TryParse(TogglePanelHotkey, out var togglePanel)
            || !ShortcutGesture.TryParse(ToggleVisibilityHotkey, out var toggleVisibility)
            || !ShortcutGesture.TryParse(ActionSearchHotkey, out var actionSearch))
        {
            ErrorMessage = IncompleteHotkey;
            return;
        }

        var gestures = new List<ShortcutGesture> { togglePanel, toggleVisibility, actionSearch };
        foreach (var hotkey in _widgetHotkeys)
        {
            if (!ShortcutGesture.TryParse(hotkey.Gesture, out var gesture))
            {
                ErrorMessage = IncompleteHotkey;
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
                current.WidgetHotkeys[hotkey.SettingsKey] = ShortcutGesture.Normalize(hotkey.Gesture);
            }

            current.ShowStatusBar = ShowStatusBar;
            current.AlwaysShowAllSources = AlwaysShowAllSources;
            current.KeepDistanceFromScreenEdges = KeepDistanceFromScreenEdges;
            current.PanelFullHeight = PanelFullHeight;
            current.Look = Look;
            current.Opacity = Opacity;
            current.HideFromScreenCapture = HideFromScreenCapture;
            current.AlwaysOnTop = AlwaysOnTop;
            current.Monitor = SelectedMonitor.DeviceName;
            IReadOnlyCollection<string> present = [.. Widgets.Select(widget => widget.Id)];
            current.DisabledWidgets = AbsentWidgets.KeepChosen(
                current.DisabledWidgets,
                present,
                Widgets.Where(widget => !widget.IsEnabled).Select(widget => widget.Id));

            // Only a choice other than the widget's own is kept, so that a widget that changes its mind is followed where nobody chose.
            current.WidgetFullScreen = AbsentWidgets.KeepChosen(
                current.WidgetFullScreen,
                present,
                Widgets.Where(widget => widget.IsFullScreenChanged).Select(widget => KeyValuePair.Create(widget.Id, widget.IsFullScreen)));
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

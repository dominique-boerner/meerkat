using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meerkat.App.Settings;

public sealed class OverlaySettings
{
    public const double DefaultPanelWidth = 680;
    public const double MinimumPanelWidth = 520;
    public const double DefaultPanelHeight = 640;
    public const double MinimumPanelHeight = 360;
    public const double MinimumSettingsWidth = 820;
    public const double MinimumSettingsHeight = 560;

    public string TogglePanelHotkey { get; set; } = "Ctrl+Alt+M";

    public string ToggleVisibilityHotkey { get; set; } = "Ctrl+Alt+H";

    public string ActionSearchHotkey { get; set; } = "Ctrl+Alt+A";

    /// <summary>The actions the user ran last through the search, the latest first, by "widget id/action id".</summary>
    public List<string> RecentActions { get; set; } = [];

    /// <summary>Combinations the user chose for hotkeys of widgets, by "widget id/hotkey id"; others use their default.</summary>
    public Dictionary<string, string> WidgetHotkeys { get; set; } = [];

    /// <summary>
    /// False leaves the status bar away: what it would have shown as a new card is told by a notification,
    /// and the panel opens by its hotkey or from the tray icon.
    /// </summary>
    public bool ShowStatusBar { get; set; } = true;

    /// <summary>
    /// True shows every source in the status bar at all times. Otherwise the bar names only those that
    /// are not fine, counts the others in one chip, and shows them all while the pointer is on it.
    /// </summary>
    public bool AlwaysShowAllSources { get; set; }

    /// <summary>
    /// Whether Meerkat is dark or light. Dark until somebody says otherwise: the bar lies on whatever is
    /// worked in, and many have a light system and a dark editor.
    /// </summary>
    public Look Look { get; set; } = Look.Dark;

    /// <summary>
    /// Position of the status bar as fractions of the screen, from 0/0 for the top left to 1/1 for the bottom
    /// right corner; the user changes it by dragging the bar.
    /// </summary>
    public double StatusBarX { get; set; } = 1;

    public double StatusBarY { get; set; }

    /// <summary>
    /// Keeps the status bar, its cards and the panel a little away from the edges of the screen. Off, they go
    /// right up to the edge, and a panel in full screen covers all of the screen apart from the taskbar.
    /// </summary>
    public bool KeepDistanceFromScreenEdges { get; set; } = true;

    /// <summary>Opacity of the status bar; the panel it grows into is always opaque.</summary>
    public double Opacity { get; set; } = 0.9;

    /// <summary>
    /// Leaves Meerkat out of shared screens, recordings and screenshots, while the user goes on seeing it.
    /// </summary>
    public bool HideFromScreenCapture { get; set; }

    /// <summary>
    /// Keeps the status bar and the panel above the windows of other applications. Off, they can be
    /// covered like any window, and come to the front when the panel is called up.
    /// </summary>
    public bool AlwaysOnTop { get; set; } = true;

    /// <summary>Display device name (e.g. \\.\DISPLAY2); null selects the primary monitor.</summary>
    public string? Monitor { get; set; }

    /// <summary>Size of the panel in device-independent pixels; the user changes it by dragging the panel's free corner.</summary>
    public double PanelWidth { get; set; } = DefaultPanelWidth;

    public double PanelHeight { get; set; } = DefaultPanelHeight;

    /// <summary>
    /// The panel reaches from the top of the screen to the bottom, apart from the taskbar and the gap at the
    /// edges, whatever page is shown. <see cref="PanelHeight"/> is kept for when this is switched off again.
    /// </summary>
    public bool PanelFullHeight { get; set; }

    // Below the minimum the widget pages no longer fit; the size of the screen is applied when the panel is placed.
    [JsonIgnore]
    public double EffectivePanelWidth => double.IsFinite(PanelWidth) ? Math.Max(MinimumPanelWidth, PanelWidth) : DefaultPanelWidth;

    [JsonIgnore]
    public double EffectivePanelHeight => double.IsFinite(PanelHeight) ? Math.Max(MinimumPanelHeight, PanelHeight) : DefaultPanelHeight;

    /// <summary>
    /// Size of the settings window in device-independent pixels; the user changes it by dragging its edges.
    /// </summary>
    public double SettingsWidth { get; set; } = MinimumSettingsWidth;

    public double SettingsHeight { get; set; } = MinimumSettingsHeight;

    // The window opens at its smallest size, which is the one its pages were laid out for.
    [JsonIgnore]
    public double EffectiveSettingsWidth => double.IsFinite(SettingsWidth) ? Math.Max(MinimumSettingsWidth, SettingsWidth) : MinimumSettingsWidth;

    [JsonIgnore]
    public double EffectiveSettingsHeight => double.IsFinite(SettingsHeight) ? Math.Max(MinimumSettingsHeight, SettingsHeight) : MinimumSettingsHeight;

    public List<string> DisabledWidgets { get; set; } = [];

    /// <summary>
    /// Whether the panel fills the screen while the page of a widget is shown, by widget id, where the user
    /// chose otherwise than the widget prefers; the others follow <c>IOverlayWidget.PrefersFullScreen</c>.
    /// </summary>
    public Dictionary<string, bool> WidgetFullScreen { get; set; } = [];

    /// <summary>Names of the plugins the user switched off; Meerkat does not load them when it starts.</summary>
    public List<string> DisabledPlugins { get; set; } = [];

    /// <summary>Names of the plugins whose folder is removed when Meerkat starts the next time.</summary>
    public List<string> PluginsToRemove { get; set; } = [];

    /// <summary>False if the page of the plugins leaves out the list of Meerkat.</summary>
    public bool UsePublicPluginList { get; set; } = true;

    /// <summary>Addresses of the lists of plugins that were added, for the plugins a team builds for itself.</summary>
    public List<string> PluginLists { get; set; } = [];

    /// <summary>The ones of <see cref="PluginLists"/> that are switched off for now.</summary>
    public List<string> PluginListsOff { get; set; } = [];

    /// <summary>
    /// True if Meerkat reads the lists of plugins by itself, when it starts and once a day, and fetches
    /// a later version of a plugin that was installed from one. False until the user switches it on:
    /// before that no list is asked unless a button is pressed.
    /// </summary>
    public bool KeepPluginsUpToDate { get; set; }

    /// <summary>
    /// The ones of <see cref="PluginLists"/> whose plugins are kept up to date as well. The list of
    /// Meerkat needs no entry. A list that was added takes part only where the user said so: nobody
    /// reviewed what it offers, and its access token would be sent without a button being pressed.
    /// </summary>
    public List<string> PluginListsKeptUpToDate { get; set; } = [];

    /// <summary>Ids of the widgets in the order the user arranged their tabs; widgets not listed follow in their built-in order.</summary>
    public List<string> WidgetOrder { get; set; } = [];

    /// <summary>
    /// Cards of the status bar the user put away, with the time they return on their own; null keeps a
    /// card away until its alert is over or says something new.
    /// </summary>
    public Dictionary<string, DateTimeOffset?> HiddenAlerts { get; set; } = [];

    public UpdateSettings Updates { get; set; } = new();

    public Dictionary<string, JsonElement> WidgetSettings { get; set; } = [];
}

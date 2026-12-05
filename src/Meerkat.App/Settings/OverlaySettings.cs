using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meerkat.App.Settings;

/// <summary>What Meerkat keeps on the screen while the panel is closed.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StatusDisplayMode>))]
public enum StatusDisplayMode
{
    /// <summary>The status bar, floating above the other windows.</summary>
    StatusBar,

    /// <summary>
    /// No status bar: a button appears when the pointer reaches the right edge of the desktop. Offered by
    /// the Linux app only.
    /// </summary>
    EdgeButton,
}

public sealed class OverlaySettings
{
    public const double DefaultPanelWidth = 680;
    public const double MinimumPanelWidth = 520;

    public string TogglePanelHotkey { get; set; } = "Ctrl+Alt+M";

    public string ToggleVisibilityHotkey { get; set; } = "Ctrl+Alt+H";

    public string ActionSearchHotkey { get; set; } = "Ctrl+Alt+A";

    /// <summary>The actions the user ran last through the search, the latest first, by "widget id/action id".</summary>
    public List<string> RecentActions { get; set; } = [];

    /// <summary>Combinations the user chose for hotkeys of widgets, by "widget id/hotkey id"; others use their default.</summary>
    public Dictionary<string, string> WidgetHotkeys { get; set; } = [];

    /// <summary>
    /// Position of the status bar as fractions of the screen, from 0/0 for the top left to 1/1 for the bottom
    /// right corner; the user changes it by dragging the bar.
    /// </summary>
    public double StatusBarX { get; set; } = 1;

    public double StatusBarY { get; set; }

    public StatusDisplayMode StatusDisplay { get; set; }

    /// <summary>Opacity of the status bar; the panel is always opaque.</summary>
    public double Opacity { get; set; } = 0.9;

    /// <summary>
    /// Leaves Meerkat out of shared screens, recordings and screenshots, while the user goes on seeing it.
    /// </summary>
    public bool HideFromScreenCapture { get; set; }

    /// <summary>Display device name (e.g. \\.\DISPLAY2); null selects the primary monitor.</summary>
    public string? Monitor { get; set; }

    /// <summary>Width of the panel in device-independent pixels; the user changes it by dragging the panel's edge.</summary>
    public double PanelWidth { get; set; } = DefaultPanelWidth;

    // Below the minimum the widget pages no longer fit; the screen width is applied when the panel is placed.
    [JsonIgnore]
    public double EffectivePanelWidth => double.IsFinite(PanelWidth) ? Math.Max(MinimumPanelWidth, PanelWidth) : DefaultPanelWidth;

    public List<string> DisabledWidgets { get; set; } = [];

    /// <summary>
    /// Ids of the widgets the user allowed to share what they report with other widgets, such as
    /// plugins. None does until it is listed here.
    /// </summary>
    public List<string> SharingWidgets { get; set; } = [];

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

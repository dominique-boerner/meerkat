using Avalonia.Controls;

namespace Meerkat.Abstractions;

public interface IOverlayWidget
{
    string Id { get; }

    string Title { get; }

    /// <summary>A glyph of the icon font of the theme, by its code point in Segoe Fluent Icons, shown next to the title in the panel.</summary>
    string Icon => "";

    /// <summary>The widget's page in the panel. Created lazily on the UI thread; return the same instance on every call.</summary>
    Control View { get; }

    /// <summary>
    /// How wide the panel needs to be while this widget's page is shown, in device-independent pixels, or null
    /// when the page needs no more than the width the user chose. A page with a wide table says so. The panel
    /// is as wide as the user set it or as the page needs, whichever is more, and the shell keeps it within the
    /// screen. Read on the UI thread when the page is chosen and when the panel is placed, not while the page
    /// changes; keep it cheap.
    /// </summary>
    double? MinimumPanelWidth => null;

    /// <summary>
    /// True when the page is best seen with the panel filling the screen, such as a board or a page that is
    /// worked in rather than glanced at. While the page is shown the panel then takes the whole screen apart
    /// from the taskbar; its tabs and head stay, and another tab gets the size the user chose. It is only the
    /// default: the user can switch it on or off for the widget in the settings. Read on the UI thread when
    /// the page is chosen, when the panel is placed and when the settings open; keep it cheap.
    /// </summary>
    bool PrefersFullScreen => false;

    /// <summary>Optional content shown above the view, for example a summary and buttons.</summary>
    Control? HeaderView => null;

    /// <summary>
    /// What can be set about the widget, as options the shell draws; null for a widget that has nothing
    /// to set. Read once when the settings open. This is the way to a settings page: it looks like every
    /// other, and what a list of options cannot say goes into <see cref="IWidgetSettings.CreateSection"/>.
    /// </summary>
    IWidgetSettings? Settings => null;

    /// <summary>
    /// A settings page the widget draws all by itself. Kept for the widgets that were built with it;
    /// a widget that has <see cref="Settings"/> is shown with those, and this is not asked for.
    /// </summary>
    [Obsolete("Describe what can be set through IOverlayWidget.Settings instead, which Meerkat draws like its own pages. A page returned here is still shown.")]
    IWidgetSettingsPage? SettingsPage => null;

    /// <summary>The widget's entry in the status bar, or null if it has nothing to report yet.</summary>
    WidgetStatus? Status => null;

    /// <summary>
    /// Further entries in the status bar, for the rare widget that watches two things worth telling apart
    /// at a glance. Most widgets say all they have to say with <see cref="Status"/>.
    /// </summary>
    IReadOnlyList<WidgetStatus> AdditionalStatuses => [];

    /// <summary>Conditions that need attention right now. Errors appear in the status bar, warnings in the panel.</summary>
    IReadOnlyList<WidgetAlert> Alerts => [];

    /// <summary>Optional card shown below the status bar, or null if the widget keeps nothing in view.</summary>
    WidgetStatusCard? StatusCard => null;

    /// <summary>Global hotkeys of the widget. Read once when the widget is registered.</summary>
    IReadOnlyList<WidgetHotkey> Hotkeys => [];

    /// <summary>
    /// What the widget offers for a machine of the shared list, shown by widgets that show the machine,
    /// such as in the menu of its card. Read on the UI thread whenever somebody asks, which is often: keep
    /// it cheap and leave what reaches the machine to the action. Raise <see cref="StatusChanged"/> when
    /// the answer changed for another reason than the machine itself.
    /// </summary>
    [Obsolete("Add the actions through IMeerkatApp.Machines.Actions instead, which a plugin without a widget can do as well. What is returned here is still offered.")]
    IReadOnlyList<WidgetMachineAction> GetMachineActions(WidgetMachine machine) => [];

    /// <summary>
    /// What the widget does on request, offered in the action search of the shell. Read on the UI thread
    /// every time the search opens, so the list may follow the widget's state; keep it cheap.
    /// </summary>
    IReadOnlyList<WidgetAction> Actions => [];

    /// <summary>
    /// What the widget lets plugins read, in a line: "Failed pipelines with the end of the log of the
    /// job that failed". Whoever reads the reports gets it along with them. Null for a widget that
    /// shares nothing, which is what most widgets do.
    /// </summary>
    string? ReportsDescription => null;

    /// <summary>
    /// What the widget knows right now, for plugins to read through <see cref="IMeerkatReports"/>.
    /// Read on the UI thread like <see cref="Actions"/>, so the list may follow the widget's state; keep
    /// it cheap and leave what takes time to <see cref="WidgetReport.Read"/>. The shell hands the list
    /// to nobody unless <see cref="ReportsDescription"/> says what is shared.
    /// </summary>
    IReadOnlyList<WidgetReport> Reports => [];

    /// <summary>
    /// Raise whenever <see cref="Status"/>, <see cref="AdditionalStatuses"/>, <see cref="Alerts"/>,
    /// <see cref="StatusCard"/> or what <see cref="GetMachineActions"/> answers changed.
    /// </summary>
    event EventHandler? StatusChanged
    {
        add { }
        remove { }
    }

    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);
}

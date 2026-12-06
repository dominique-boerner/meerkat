namespace Meerkat.Abstractions;

/// <summary>
/// Something a widget knows and lets plugins read, as text: a pipeline that failed with the end of its
/// log, the state of the containers of a machine. A widget lists its reports in
/// <see cref="IOverlayWidget.Reports"/>; plugins reach them through <see cref="IMeerkatReports"/>, and
/// only once the user allowed this widget to share.
/// </summary>
public sealed class WidgetReport
{
    /// <summary>Identifies the report within the widget, and stays the same while it is about the same thing.</summary>
    public required string Id { get; init; }

    /// <summary>
    /// What kind of thing the report is about, as a word the widget chose and documents:
    /// "pipeline-failed". Whoever offers an action decides by it whether the action fits. There is no
    /// list of kinds, so prefix what is not obvious with something of your own.
    /// </summary>
    public required string Kind { get; init; }

    /// <summary>What the report is about, in a line: "Failed pipeline · shop · main · #4711".</summary>
    public required string Title { get; init; }

    /// <summary>How things stand with what the report is about; <see cref="WidgetSeverity.Ok"/> for a report that only describes.</summary>
    public WidgetSeverity Severity { get; init; } = WidgetSeverity.Ok;

    /// <summary>Since when things stand that way, where the widget knows.</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>
    /// Returns the report as plain text. Called only when somebody asks for it, so it may take a request
    /// to fetch what is not at hand, such as a log. Leave out what must not leave the widget, such as
    /// tokens: the reader may pass the text on. It may throw; the reader has to cope with that.
    /// </summary>
    public required Func<CancellationToken, Task<string>> Read { get; init; }
}

/// <summary>A running widget that has something to share, and what it shares right now.</summary>
/// <param name="WidgetId">The <see cref="IOverlayWidget.Id"/> of the widget.</param>
/// <param name="WidgetTitle">Its <see cref="IOverlayWidget.Title"/>.</param>
/// <param name="Description">What the widget shares when it is allowed to, from <see cref="IOverlayWidget.ReportsDescription"/>.</param>
/// <param name="IsShared">False as long as the user did not allow the widget to share; <paramref name="Reports"/> is empty then.</param>
/// <param name="Reports">The reports of the widget as they are now.</param>
public sealed record WidgetReportSource(string WidgetId, string WidgetTitle, string Description, bool IsShared, IReadOnlyList<WidgetReport> Reports);

/// <summary>A report an action was started on, and the widget it belongs to.</summary>
/// <param name="WidgetId">The <see cref="IOverlayWidget.Id"/> of the widget that reports.</param>
/// <param name="WidgetTitle">Its <see cref="IOverlayWidget.Title"/>.</param>
public sealed record WidgetReportContext(string WidgetId, string WidgetTitle, WidgetReport Report);

/// <summary>
/// An action a plugin offers on a report, as the widget that reports sees it: a button to show next to
/// what the report is about, and below it what the action last said.
/// </summary>
public sealed class WidgetReportAction
{
    /// <summary>Identifies the action among those offered for the report.</summary>
    public required string Id { get; init; }

    /// <summary>What the button says.</summary>
    public required string Label { get; init; }

    /// <summary>The plugin that offers the action, to say whose answer it is: as a tooltip of the button, for example.</summary>
    public required string Owner { get; init; }

    /// <summary>True while the action runs; show that instead of the button.</summary>
    public bool IsRunning { get; init; }

    /// <summary>
    /// What the action said when it last ran on this report, until the user puts it away or the report
    /// is gone; null before that. Meerkat keeps it, so it is still there after the widget refreshed.
    /// </summary>
    public WidgetActionResult? Result { get; init; }

    /// <summary>
    /// Runs the action and returns what it said, which is also kept as <see cref="Result"/>. It never
    /// throws; an action that failed says so in its result. Call it on the UI thread.
    /// </summary>
    public required Func<CancellationToken, Task<WidgetActionResult>> Run { get; init; }

    /// <summary>Puts <see cref="Result"/> away. Offer this next to every result that is shown.</summary>
    public required Action Dismiss { get; init; }
}

/// <summary>
/// What widgets report, for plugins to read and to act on. The user decides for every widget whether
/// it shares, in its settings, and nothing is shared until they did.
/// </summary>
public interface IMeerkatReports
{
    /// <summary>
    /// Raised on the UI thread when a widget started or stopped sharing, when the reports that are
    /// offered changed, and when an action was added, started, finished or its result put away. Do not
    /// answer it by raising <see cref="IOverlayWidget.StatusChanged"/> unless what the widget shows in
    /// the status bar did change.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>
    /// The actions of plugins on reports. An action is handed the one report the user chose it on,
    /// whether the widget may be read without asking or not.
    /// </summary>
    IContributions<WidgetReportContext> Actions { get; }

    /// <summary>
    /// The running widgets that have something to share, with their reports where the user allowed it.
    /// A widget that is switched off, suspended or shares nothing at all is not among them. Call it on
    /// the UI thread, as the widgets are asked right then.
    /// </summary>
    IReadOnlyList<WidgetReportSource> All();

    /// <summary>
    /// The actions offered for a report, in the order they were added. For the widget that reports: it
    /// offers each. Empty when the report is not offered now; whether the user lets the widget be read
    /// without asking makes no difference here.
    /// Call it on the UI thread.
    /// </summary>
    IReadOnlyList<WidgetReportAction> ActionsFor(string widgetId, string reportId);
}

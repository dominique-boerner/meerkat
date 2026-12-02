namespace Meerkat.Abstractions;

/// <summary>
/// Something a widget knows and lets other widgets read, as text: a pipeline that failed with the end of
/// its log, the state of the containers of a machine. A widget lists its reports in
/// <see cref="IOverlayWidget.Reports"/>; other widgets reach them through <see cref="IWidgetReports"/>,
/// and only once the user allowed this widget to share.
/// </summary>
public sealed class WidgetReport
{
    /// <summary>Identifies the report within the widget, and stays the same while it is about the same thing.</summary>
    public required string Id { get; init; }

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

/// <summary>
/// Lets a widget read what other widgets share. The user decides for every widget whether it shares, in
/// its settings, and nothing is shared until they did.
/// </summary>
public interface IWidgetReports
{
    /// <summary>
    /// Raised on the UI thread when a widget started or stopped sharing, or when the reports that are
    /// offered changed. Do not answer it by raising <see cref="IOverlayWidget.StatusChanged"/> unless
    /// what the widget shows in the status bar did change.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>
    /// The running widgets that have something to share, with their reports where the user allowed it.
    /// A widget that is switched off, suspended or shares nothing at all is not among them. Call it on
    /// the UI thread, as the widgets are asked right then.
    /// </summary>
    IReadOnlyList<WidgetReportSource> All();
}

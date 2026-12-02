using System.Windows.Input;

namespace Meerkat.Abstractions;

/// <summary>
/// What somebody found out about a <see cref="WidgetReport"/>: why a pipeline failed, which lines of its
/// log say so, what to do next. Another widget attaches it through <see cref="IWidgetFindings"/>, and the
/// widget the report belongs to shows it where it shows the problem, with the template
/// <c>Overlay.Finding</c> of the theme. What crosses from one widget to the other is text, never a view.
/// </summary>
public sealed class WidgetFinding
{
    /// <summary>What kind of finding this is, as a heading: "Probable cause".</summary>
    public required string Title { get; init; }

    /// <summary>The finding itself, in a sentence or two.</summary>
    public required string Text { get; init; }

    /// <summary>Who found it and how, in a few words: "Log hints", or the name of a model and how long it took.</summary>
    public string? Source { get; init; }

    /// <summary>What the finding rests on, in groups such as the lines of a log or of a commit.</summary>
    public IReadOnlyList<WidgetFindingEvidence> Evidence { get; init; } = [];

    /// <summary>What to do about it, where that can be said.</summary>
    public string? NextStep { get; init; }

    /// <summary>What the card offers to do, as buttons.</summary>
    public IReadOnlyList<WidgetFindingAction> Actions { get; init; } = [];

    /// <summary>A line below everything else, such as what was read to get here and where it was sent.</summary>
    public string? Note { get; init; }
}

/// <summary>Lines that belong together and back a finding up.</summary>
/// <param name="Title">Where they are from: "Job test:integration".</param>
public sealed record WidgetFindingEvidence(string Title, IReadOnlyList<WidgetFindingLine> Lines);

/// <param name="Label">A few characters in front of the line, such as its number or "+" and "-".</param>
public sealed record WidgetFindingLine(string Label, string Text);

/// <summary>A button on the card of a finding.</summary>
public sealed class WidgetFindingAction
{
    private ICommand? _command;

    /// <summary>The word on the button, such as "Analyse again".</summary>
    public required string Label { get; init; }

    /// <summary>
    /// Does it. Called on the UI thread, by the widget that shows the card. Catch what can go wrong and
    /// say it with a finding: nobody else is there to tell the user.
    /// </summary>
    public required Func<Task> Run { get; init; }

    /// <summary>Runs <see cref="Run"/>; what the template of the theme binds its button to.</summary>
    public ICommand Command => _command ??= new RunCommand(Run);

    private sealed class RunCommand(Func<Task> run) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public async void Execute(object? parameter) => await run();
    }
}

/// <summary>
/// An offer to look into the reports of other widgets on request. While it stands, widgets that share
/// show a button with its <paramref name="Label"/> next to what they report.
/// </summary>
/// <param name="Label">The word on the button, such as "Why?".</param>
/// <param name="Explain">
/// Looks into a report and returns what it found, or null if that was nothing. It may take its time and
/// it may throw; the widget that asked says so, with the message of the exception.
/// </param>
public sealed record WidgetExplainer(string Label, Func<WidgetReportSource, WidgetReport, CancellationToken, Task<WidgetFinding?>> Explain);

/// <summary>
/// Lets a widget add to what another one shows: a finding is attached to a report, and the widget the
/// report belongs to shows it. It is bound to the same switch as reading: nothing can be attached to
/// the reports of a widget the user did not allow to share. Call all of it on the UI thread.
/// </summary>
public interface IWidgetFindings
{
    /// <summary>
    /// Raised on the UI thread when a finding was attached or taken away, when an explainer came or
    /// went, and when a widget started or stopped sharing. A widget that shows findings looks them up
    /// again then.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>
    /// The explainer on offer, or null while no widget offers one. Should two widgets offer one, it is
    /// the one that did so last.
    /// </summary>
    WidgetExplainer? Explainer { get; }

    /// <summary>Offers to look into reports on request, until what is returned is disposed of.</summary>
    IDisposable Offer(WidgetExplainer explainer);

    /// <summary>
    /// True if <see cref="ExplainAsync"/> would ask somebody: an explainer is offered and the report is
    /// shared. A widget shows the button for its report only then.
    /// </summary>
    bool CanExplain(string widgetId, string reportId);

    /// <summary>
    /// Has the <see cref="Explainer"/> look into a report and attaches what it found. Returns null when
    /// <see cref="CanExplain"/> is false or nothing was found, and throws what the explainer throws.
    /// </summary>
    Task<WidgetFinding?> ExplainAsync(string widgetId, string reportId, CancellationToken cancellationToken);

    /// <summary>What was found out about a report, or null. A widget asks this for its own reports, to show it.</summary>
    WidgetFinding? FindingFor(string widgetId, string reportId);

    /// <summary>
    /// Attaches a finding to a report of another widget, or takes it away with null. Ignored for a report
    /// that is not shared. The finding goes when its report does, or when the user stops the sharing.
    /// </summary>
    void SetFinding(string widgetId, string reportId, WidgetFinding? finding);
}

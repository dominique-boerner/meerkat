using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Widgets.Git.ViewModels;

/// <summary>The actions plugins offer on a run that failed, shown on its row.</summary>
public sealed partial class GitWidgetViewModel
{
    /// <summary>The id of the report about a run, which is also what an action on it is asked for by.</summary>
    public static string GetReportId(PipelineRun run) => $"pipeline:{run.Project.Id}/{run.Id}";

    private void OnReportActionsChanged(object? sender, EventArgs e) => ApplyReportActions();

    /// <summary>
    /// Puts on every row the actions offered for its report, with what they said. The shell keeps
    /// both, so they are looked up again after every refresh, which makes the rows anew.
    /// </summary>
    private void ApplyReportActions()
    {
        if (_app is null)
        {
            return;
        }

        foreach (var row in Pipelines.Select(row => row.ReportActions).Concat(Schedules.Select(row => row.ReportActions)))
        {
            // Nothing comes back while the widget may not share, so the switch of the user decides here as well.
            row.Actions = row.ReportId is { } id
                ? [.. _app.Reports.ActionsFor(GitWidget.WidgetId, id).Select(action => new ReportActionViewModel(action, () => _cancellation?.Token ?? CancellationToken.None))]
                : [];
        }
    }
}

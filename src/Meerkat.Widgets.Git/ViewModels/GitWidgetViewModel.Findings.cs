using CommunityToolkit.Mvvm.Input;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Widgets.Git.ViewModels;

/// <summary>What other widgets found out about a run that failed, shown on its row.</summary>
public sealed partial class GitWidgetViewModel
{
    // Kept by report and not on the rows: an answer may take a minute, and the rows are made anew meanwhile.
    private readonly HashSet<string> _explaining = [];
    private readonly Dictionary<string, string> _explainNotes = [];

    /// <summary>The id of the report about a run, which is also what a finding about it is kept under.</summary>
    public static string GetReportId(PipelineRun run) => $"pipeline:{run.Project.Id}/{run.Id}";

    private void OnFindingsChanged(object? sender, EventArgs e) => ApplyFindings();

    /// <summary>
    /// Puts the findings on the rows they are about, and the button on those that can be asked about.
    /// The shell keeps the findings, so they are looked up again after every refresh.
    /// </summary>
    private void ApplyFindings()
    {
        if (_findings is null)
        {
            return;
        }

        var explanations = Pipelines.Select(row => row.Explanation).Concat(Schedules.Select(row => row.Explanation)).ToList();
        foreach (var explanation in explanations)
        {
            if (explanation.ReportId is not { } id)
            {
                continue;
            }

            explanation.Finding = _findings.FindingFor(GitWidget.WidgetId, id);

            // No button next to an answer: asking again is up to whoever gave it.
            explanation.Label = explanation.Finding is null && _findings.CanExplain(GitWidget.WidgetId, id) ? _findings.Explainer?.Label : null;
            explanation.IsBusy = _explaining.Contains(id);
            explanation.Note = explanation.Finding is null ? _explainNotes.GetValueOrDefault(id) : null;
        }

        // What was said about a run that is no longer shown is not said about the next one.
        var shown = explanations.Select(explanation => explanation.ReportId).ToHashSet();
        foreach (var id in _explainNotes.Keys.Where(id => !shown.Contains(id)).ToList())
        {
            _explainNotes.Remove(id);
        }
    }

    // Each run is asked about on its own, so one that is being looked into does not block the others.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ExplainAsync(ExplanationViewModel explanation)
    {
        if (_findings is null || explanation.ReportId is not { } id || !_explaining.Add(id))
        {
            return;
        }

        _explainNotes.Remove(id);
        ApplyFindings();
        try
        {
            // The finding reaches the row through Changed, also the row that replaced this one meanwhile.
            if (await _findings.ExplainAsync(GitWidget.WidgetId, id, _cancellation?.Token ?? CancellationToken.None) is null)
            {
                _explainNotes[id] = "Nothing was found.";
            }
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped while the other one was at work.
        }
        catch (Exception exception)
        {
            // Whatever the other widget throws ends here: it must not take this one down.
            _explainNotes[id] = $"That did not work: {exception.Message}";
        }
        finally
        {
            _explaining.Remove(id);
            ApplyFindings();
        }
    }
}

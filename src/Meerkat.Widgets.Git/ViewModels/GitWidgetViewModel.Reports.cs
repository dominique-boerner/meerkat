using System.Globalization;
using System.Text;
using Meerkat.Abstractions;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Widgets.Git.ViewModels;

/// <summary>What the widget lets plugins read and act on, once the user allowed it in the settings.</summary>
public sealed partial class GitWidgetViewModel
{
    /// <summary>Says in the settings what is shared, before the user allows it.</summary>
    public const string ReportsDescription =
        "The pipelines or workflow runs it shows, and for one that failed its stages and the end of the log of the jobs that failed.";

    /// <summary>The kind of the report about a run that failed, scheduled or not; what an action for failures looks for.</summary>
    public const string FailedPipelineKind = "pipeline-failed";

    /// <summary>The kind of the report that lists all runs that are shown.</summary>
    public const string PipelinesKind = "pipelines";

    /// <summary>The kind of the report that says the server cannot be reached or refuses the token.</summary>
    public const string ConnectionKind = "git-connection-failed";

    private const string OverviewReportId = "pipelines";
    private const string ConnectionReportId = "connection";

    /// <summary>
    /// One report per run that failed, and one that lists all runs. The logs are only fetched when a
    /// report is read, so listing them costs no request.
    /// </summary>
    public IReadOnlyList<WidgetReport> Reports
    {
        get
        {
            if (Failure is { } failure)
            {
                // What is shown is out of date then, and that is all there is to say. A widget that is
                // simply not set up says nothing, as it does in the status bar.
                return failure.AlertSeverity is { } severity
                    ?
                    [
                        new WidgetReport
                        {
                            Id = ConnectionReportId,
                            Kind = ConnectionKind,
                            Title = failure.Title,
                            Severity = severity,
                            Since = _failingSince,
                            Read = _ => Task.FromResult($"{failure.Title}. {failure.Message}".Trim()),
                        },
                    ]
                    : [];
            }

            var pipeline = Terminology.PipelineSingular.ToLowerInvariant();
            var reports = new List<WidgetReport>();
            foreach (var row in Pipelines.Where(row => row.IsFailed).OrderByDescending(row => row.Run.UpdatedAt))
            {
                reports.Add(new WidgetReport
                {
                    Id = GetReportId(row.Run),
                    Kind = FailedPipelineKind,
                    Title = $"Failed {pipeline} · {row.ProjectName} · {row.RefText} · {row.Run.Number}",
                    Severity = WidgetSeverity.Error,
                    Since = row.Run.UpdatedAt,
                    Read = cancellationToken => ReadFailureAsync(row.Run, row.Stages, schedule: null, cancellationToken),
                });
            }

            // A scheduled run that is also the latest of its branch is among the pipelines already, unless
            // its failure is settled there: then there is no report about it among these.
            var listed = Pipelines.Where(row => row.IsFailed).Select(row => (row.Run.Project.Id, row.Run.Id)).ToHashSet();
            foreach (var row in Schedules.Where(row => row.IsFailed))
            {
                if (row.Schedule.LastRun is not { } run || listed.Contains((run.Project.Id, run.Id)))
                {
                    continue;
                }

                reports.Add(new WidgetReport
                {
                    Id = GetReportId(run),
                    Kind = FailedPipelineKind,
                    Title = $"Failed scheduled {pipeline} · {row.ProjectName} · {row.Name}",
                    Severity = WidgetSeverity.Error,
                    Since = run.UpdatedAt,
                    Read = cancellationToken => ReadFailureAsync(run, stages: null, row.Name, cancellationToken),
                });
            }

            // As in the status bar, a settled failure counts neither way.
            var counted = Pipelines.Where(row => !row.Run.IsSettled).ToList();
            if (counted.Count > 0)
            {
                var overview = DescribePipelines();
                reports.Add(new WidgetReport
                {
                    Id = OverviewReportId,
                    Kind = PipelinesKind,
                    Title = $"{Terminology.PipelinesTitle} · {counted.Count(row => !row.IsFailed)} of {counted.Count} not failed",
                    Read = _ => Task.FromResult(overview),
                });
            }

            return reports;
        }
    }

    private static string Word(PipelineStatus status) => status switch
    {
        PipelineStatus.Success => "successful",
        PipelineStatus.Failed => "failed",
        PipelineStatus.Running => "running",
        PipelineStatus.Waiting => "waiting",
        _ => "not run",
    };

    private static string Time(DateTimeOffset time) => time.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private string DescribePipelines()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"{Terminology.PipelinesTitle} on {Terminology.ProviderName}, the latest of each branch:");
        foreach (var row in Pipelines)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- {row.Run.Project.Name} · {row.RefText} · {row.Run.Number}: {Describe(row)}, last change {Time(row.Run.UpdatedAt)}");
        }

        return text.ToString().TrimEnd();
    }

    private static string Describe(PipelineRowViewModel row) => row.Run switch
    {
        { IsMerged: true } => "failed, merged since",
        { IsSuperseded: true } => "failed, a newer tag succeeded since",
        _ => Word(row.Status),
    };

    /// <summary>Says what failed and why, as far as the provider tells: the stages and the end of the logs.</summary>
    private async Task<string> ReadFailureAsync(PipelineRun run, IReadOnlyList<PipelineStage>? stages, string? schedule, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        var branch = string.IsNullOrEmpty(run.WorkflowName) ? run.Ref : $"{run.Ref} ({run.WorkflowName})";
        text.AppendLine(CultureInfo.InvariantCulture, $"{Terminology.PipelineSingular} {run.Number} of {run.Project.Name} on {branch} failed on {Terminology.ProviderName}.");
        if (schedule is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"It was started by the schedule \"{schedule}\".");
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"Last change: {Time(run.UpdatedAt)}");

        // The provider of the moment the report is read: the settings may have changed since it was listed.
        if (_provider is not { } provider)
        {
            text.AppendLine("Its log cannot be read: the widget is not connected.");
            return text.ToString().TrimEnd();
        }

        try
        {
            stages ??= await provider.GetStagesAsync(run, cancellationToken);
            if (stages.Count > 0)
            {
                var noun = provider.Kind == GitProviderKind.GitHub ? "Jobs" : "Stages";
                text.AppendLine(CultureInfo.InvariantCulture, $"{noun}: {string.Join(" · ", stages.Select(stage => $"{stage.Name} {Word(stage.Status)}"))}");
            }

            var jobs = await provider.GetFailedJobsAsync(run, cancellationToken);
            if (jobs.Count == 0)
            {
                text.AppendLine($"{Terminology.ProviderName} names no job that failed.");
            }

            foreach (var job in jobs)
            {
                text.AppendLine();
                if (job.Note is not null)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"Job {job.Name} failed. {job.Note}");
                    continue;
                }

                if (job.Log.Length == 0)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"Job {job.Name} failed and wrote no log.");
                    continue;
                }

                text.AppendLine(CultureInfo.InvariantCulture, $"Job {job.Name} failed. The end of its log:");
                foreach (var line in job.Log.Split('\n'))
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"  {line}");
                }
            }
        }
        catch (GitProviderException exception)
        {
            // What is known so far is still worth reading; the reader is told what is missing.
            text.AppendLine(CultureInfo.InvariantCulture, $"The log could not be read: {exception.Message}");
        }

        return text.ToString().TrimEnd();
    }
}

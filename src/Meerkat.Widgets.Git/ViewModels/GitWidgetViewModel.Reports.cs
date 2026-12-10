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
        "The pipelines or workflow runs it shows, and for one that failed its stages, the jobs that failed and what their logs say.";

    /// <summary>The kind of the report about a run that failed, scheduled or not; what an action for failures looks for.</summary>
    public const string FailedPipelineKind = "pipeline-failed";

    /// <summary>The kind of the report that lists all runs that are shown.</summary>
    public const string PipelinesKind = "pipelines";

    /// <summary>The kind of the report that says the server cannot be reached or refuses the token.</summary>
    public const string ConnectionKind = "git-connection-failed";

    /// <summary>The section of a report about a failed run that says which run it is, and when it failed.</summary>
    public const string SummarySection = "summary";

    /// <summary>The section with the stages of the run, or its jobs on GitHub, and how each ended.</summary>
    public const string StagesSection = "stages";

    /// <summary>The section that names the jobs that failed, and why the provider says they did.</summary>
    public const string JobsSection = "jobs";

    /// <summary>The section with the end of the log of the jobs that failed.</summary>
    public const string LogSection = "log";

    /// <summary>The section with the lines further up in those logs that speak of an error.</summary>
    public const string LogErrorsSection = "log-errors";

    public const string SummarySectionTitle = "Which run failed, and when";
    public const string StagesSectionTitle = "Its stages, and how each ended";
    public const string JobsSectionTitle = "The jobs that failed, and why the provider says they did";
    public const string LogSectionTitle = "The end of the logs of the jobs that failed";
    public const string LogErrorsSectionTitle = "Lines further up in those logs that speak of an error";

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
                reports.Add(ReportFailure(row.Run, $"Failed {pipeline} · {row.ProjectName} · {row.RefText} · {row.Run.Number}", row.Stages, schedule: null));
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

                reports.Add(ReportFailure(run, $"Failed scheduled {pipeline} · {row.ProjectName} · {row.Name}", stages: null, row.Name));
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

    /// <summary>
    /// The report about a run that failed, in sections a reader can choose among: what failed, its
    /// stages, the jobs that failed, the end of their logs, and the errors further up in them.
    /// </summary>
    private WidgetReport ReportFailure(PipelineRun run, string title, IReadOnlyList<PipelineStage>? stages, string? schedule)
    {
        // The sections need the same requests, which are made once for all of them, when the first one is read.
        var details = new FailureDetails(cancellationToken => ReadFailureAsync(run, stages, cancellationToken));
        WidgetReportSection[] sections =
        [
            new() { Id = SummarySection, Title = SummarySectionTitle, Read = _ => Task.FromResult(DescribeFailure(run, schedule)) },
            new() { Id = StagesSection, Title = StagesSectionTitle, Read = async cancellationToken => (await details.ReadAsync(cancellationToken)).Stages },
            new() { Id = JobsSection, Title = JobsSectionTitle, Read = async cancellationToken => (await details.ReadAsync(cancellationToken)).Jobs },
            new() { Id = LogSection, Title = LogSectionTitle, Read = async cancellationToken => (await details.ReadAsync(cancellationToken)).Logs },
            new() { Id = LogErrorsSection, Title = LogErrorsSectionTitle, Read = async cancellationToken => (await details.ReadAsync(cancellationToken)).Errors },
        ];
        return new WidgetReport
        {
            Id = GetReportId(run),
            Kind = FailedPipelineKind,
            Title = title,
            Severity = WidgetSeverity.Error,
            Since = run.UpdatedAt,
            Sections = sections,
            Read = cancellationToken => WidgetReport.ReadSectionsAsync(sections, cancellationToken),
        };
    }

    private string DescribeFailure(PipelineRun run, string? schedule)
    {
        var text = new StringBuilder();
        var branch = string.IsNullOrEmpty(run.WorkflowName) ? run.Ref : $"{run.Ref} ({run.WorkflowName})";
        text.AppendLine(CultureInfo.InvariantCulture, $"{Terminology.PipelineSingular} {run.Number} of {run.Project.Name} on {branch} failed on {Terminology.ProviderName}.");
        if (schedule is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"It was started by the schedule \"{schedule}\".");
        }

        text.Append(CultureInfo.InvariantCulture, $"Last change: {Time(run.UpdatedAt)}");
        return text.ToString();
    }

    /// <summary>
    /// Asks the provider what failed and why, and says it section by section. What could not be asked
    /// is said where it is missing, so that a reader knows why there is no log.
    /// </summary>
    private async Task<FailureText> ReadFailureAsync(PipelineRun run, IReadOnlyList<PipelineStage>? stages, CancellationToken cancellationToken)
    {
        // The provider of the moment the report is read: the settings may have changed since it was listed.
        if (_provider is not { } provider)
        {
            return new FailureText(string.Empty, "Its jobs and their logs cannot be read: the widget is not connected.", string.Empty, string.Empty);
        }

        string stagesText;
        try
        {
            stages ??= await provider.GetStagesAsync(run, cancellationToken);
            var noun = provider.Kind == GitProviderKind.GitHub ? "Jobs" : "Stages";
            stagesText = stages.Count == 0 ? string.Empty : $"{noun}: {string.Join(" · ", stages.Select(stage => $"{stage.Name} {Word(stage.Status)}"))}";
        }
        catch (GitProviderException exception)
        {
            // What is known otherwise is still worth reading; the reader is told what is missing.
            stagesText = $"Its stages could not be read: {exception.Message}";
        }

        IReadOnlyList<FailedJob> jobs;
        try
        {
            jobs = await provider.GetFailedJobsAsync(run, cancellationToken);
        }
        catch (GitProviderException exception)
        {
            return new FailureText(stagesText, $"The jobs that failed and their logs could not be read: {exception.Message}", string.Empty, string.Empty);
        }

        if (jobs.Count == 0)
        {
            return new FailureText(stagesText, $"{Terminology.ProviderName} names no job that failed.", string.Empty, string.Empty);
        }

        var names = new StringBuilder("Jobs that failed:");
        var logs = new StringBuilder();
        var errors = new StringBuilder();
        foreach (var job in jobs)
        {
            names.AppendLine().Append(CultureInfo.InvariantCulture, $"- {job.Name}");
            if (job.Reason is not null)
            {
                names.Append(CultureInfo.InvariantCulture, $" ({job.Reason})");
            }

            if (job.Note is not null)
            {
                names.Append(CultureInfo.InvariantCulture, $": {job.Note}");
                continue;
            }

            if (job.Log.Length == 0)
            {
                names.Append(": It wrote no log.");
                continue;
            }

            Quote(logs, $"Job {job.Name}, the end of its log:", job.Log);
            if (job.Errors.Length > 0)
            {
                Quote(errors, $"Job {job.Name}, lines further up in its log that speak of an error ({JobLog.LeftOut} stands for lines left out):", job.Errors);
            }
        }

        return new FailureText(stagesText, names.ToString(), logs.ToString(), errors.ToString());
    }

    private static void Quote(StringBuilder text, string heading, string lines)
    {
        if (text.Length > 0)
        {
            text.AppendLine().AppendLine();
        }

        text.Append(heading);
        foreach (var line in lines.Split('\n'))
        {
            text.AppendLine().Append(CultureInfo.InvariantCulture, $"  {line}");
        }
    }

    /// <summary>What the sections of a report about a failed run say; a section with nothing to say is empty.</summary>
    private sealed record FailureText(string Stages, string Jobs, string Logs, string Errors);

    /// <summary>
    /// Asks once for all sections of a report. An answer that failed or was cancelled is asked for again,
    /// so that a reader who gave up does not leave the report unreadable for the next one.
    /// </summary>
    private sealed class FailureDetails(Func<CancellationToken, Task<FailureText>> read)
    {
        private Task<FailureText>? _reading;

        public Task<FailureText> ReadAsync(CancellationToken cancellationToken)
        {
            if (_reading is null || _reading.IsFaulted || _reading.IsCanceled)
            {
                _reading = read(cancellationToken);
            }

            return _reading;
        }
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Widgets.Git.ViewModels;

public sealed partial class PipelineRowViewModel : ObservableObject
{
    private readonly GitTerminology _terminology;
    private readonly PipelineStage? _failedStage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailText))]
    private string _timeText = string.Empty;

    public PipelineRowViewModel(PipelineRun run, IReadOnlyList<PipelineStage> stages, GitTerminology terminology, DateTimeOffset now)
    {
        Run = run;
        Explanation = new ExplanationViewModel(GitWidgetViewModel.GetReportId(run));
        Stages = stages;
        _terminology = terminology;
        _failedStage = stages.FirstOrDefault(stage => stage.Status == PipelineStatus.Failed);
        UpdateTime(now);
    }

    public PipelineRun Run { get; }

    /// <summary>What another widget found out about the run, and the button that asks for it.</summary>
    public ExplanationViewModel Explanation { get; }

    public IReadOnlyList<PipelineStage> Stages { get; }

    public PipelineStatus Status => Run.Status;

    public bool IsFailed => Status == PipelineStatus.Failed;

    public bool IsNotFailed => !IsFailed;

    /// <summary>The last path segment; the group or owner is the same for most rows and only adds noise.</summary>
    public string ProjectName => Run.Project.Name[(Run.Project.Name.LastIndexOf('/') + 1)..];

    public string RefText => string.IsNullOrEmpty(Run.WorkflowName) ? Run.Ref : $"{Run.Ref} · {Run.WorkflowName}";

    public string StatusText
    {
        get
        {
            switch (Status)
            {
                case PipelineStatus.Success:
                    return "successful";
                case PipelineStatus.Failed:
                    return "failed";
                case PipelineStatus.Running when Stages.Count > 0:
                    return $"running · {Stages.Count(stage => stage.Status == PipelineStatus.Success)}/{Stages.Count}";
                case PipelineStatus.Running:
                    return "running";
                case PipelineStatus.Waiting:
                    var waitingStage = Stages.FirstOrDefault(stage => stage.Status == PipelineStatus.Waiting);
                    return waitingStage is null ? "waiting" : $"waiting · {waitingStage.Name}";
                default:
                    return "canceled";
            }
        }
    }

    public string DetailText =>
        $"{(_failedStage is null ? "Failed" : $"Failed in {_failedStage.Name}")} · {_terminology.PipelineSingular} {Run.Number} · {TimeText}";

    /// <summary>The log of the failed job if the provider named one, otherwise the pipeline page.</summary>
    public string JobLogUrl => string.IsNullOrEmpty(_failedStage?.LogUrl) ? Run.WebUrl : _failedStage.LogUrl;

    public string WebUrl => Run.WebUrl;

    public void UpdateTime(DateTimeOffset now) =>
        TimeText = Status == PipelineStatus.Running
            ? $"for {RelativeTime.Format(now - (Run.StartedAt ?? Run.UpdatedAt))}"
            : $"{RelativeTime.Format(now - Run.UpdatedAt)} ago";
}

public sealed partial class ScheduleRowViewModel : ObservableObject
{
    [ObservableProperty]
    private string _timeText = string.Empty;

    [ObservableProperty]
    private string _detailText = string.Empty;

    public ScheduleRowViewModel(PipelineSchedule schedule, DateTimeOffset now)
    {
        Schedule = schedule;
        Explanation = new ExplanationViewModel(schedule.LastRun is { } run ? GitWidgetViewModel.GetReportId(run) : null);
        UpdateTime(now);
    }

    public PipelineSchedule Schedule { get; }

    /// <summary>What another widget found out about the last run, and the button that asks for it.</summary>
    public ExplanationViewModel Explanation { get; }

    /// <summary>The state of the last run. A schedule that has not run yet is waiting for its first one.</summary>
    public PipelineStatus Status => Schedule.LastRun?.Status ?? PipelineStatus.Waiting;

    public bool IsFailed => Status == PipelineStatus.Failed;

    public string ProjectName => Schedule.Project.Name[(Schedule.Project.Name.LastIndexOf('/') + 1)..];

    public string Name => Schedule.Name;

    public string StatusText => Schedule.LastRun?.Status switch
    {
        null => "not run yet",
        PipelineStatus.Success => "successful",
        PipelineStatus.Failed => "failed",
        PipelineStatus.Running => "running",
        PipelineStatus.Waiting => "waiting",
        _ => "canceled",
    };

    /// <summary>The last run, or the page of the schedule as long as there is none.</summary>
    public string WebUrl => Schedule.LastRun?.WebUrl ?? Schedule.WebUrl;

    public void UpdateTime(DateTimeOffset now)
    {
        TimeText = Schedule.LastRun switch
        {
            null => string.Empty,
            { Status: PipelineStatus.Running } run => $"for {RelativeTime.Format(now - (run.StartedAt ?? run.UpdatedAt))}",
            var run => $"{RelativeTime.Format(now - run.UpdatedAt)} ago",
        };

        var next = Schedule switch
        {
            { IsActive: false } => "inactive",
            { NextRunAt: { } time } => $"next in {RelativeTime.Format(time - now)}",
            _ => null,
        };
        DetailText = next is null ? Schedule.Ref : $"{Schedule.Ref} · {next}";
    }
}

public sealed partial class ChangeRequestRowViewModel(ChangeRequest changeRequest, DateTimeOffset now) : ObservableObject
{
    [ObservableProperty]
    private string _timeText = $"{RelativeTime.Format(now - changeRequest.UpdatedAt)} ago";

    public string Reference => changeRequest.Reference;

    public string Title => changeRequest.Title;

    public string ProjectName => changeRequest.ProjectName;

    public string Author => changeRequest.Author;

    public string WebUrl => changeRequest.WebUrl;

    public void UpdateTime(DateTimeOffset now) => TimeText = $"{RelativeTime.Format(now - changeRequest.UpdatedAt)} ago";
}

public enum GitTab
{
    Pipelines,
    ReviewRequests,
    MyChangeRequests,
    Schedules,
}

public sealed partial class GitTabViewModel(GitTab tab) : ObservableObject
{
    [ObservableProperty]
    private string _label = string.Empty;

    [ObservableProperty]
    private int _count;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>Highlights the count, used for reviews that are waiting for the user.</summary>
    [ObservableProperty]
    private bool _needsAttention;

    /// <summary>False for a tab that has nothing to show for most users, as long as it is empty.</summary>
    [ObservableProperty]
    private bool _isVisible = true;

    public GitTab Tab { get; } = tab;
}

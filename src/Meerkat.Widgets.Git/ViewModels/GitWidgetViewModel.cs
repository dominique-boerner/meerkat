using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Widgets.Git.ViewModels;

public sealed partial class GitWidgetViewModel : ObservableObject
{
    public const string RetryActionId = "retry-failed-pipeline";
    public const string ShowFailedSchedulesActionId = "show-failed-schedules";

    private static readonly TimeSpan ClockInterval = TimeSpan.FromSeconds(5);

    private readonly IGitProviderFactory _providerFactory;
    private readonly GitSettingsSource _settingsSource;
    private readonly IOverlayState _overlayState;
    private readonly IOverlayCommands _overlayCommands;
    private readonly TimeProvider _timeProvider;
    private readonly IMeerkatApp? _app;

    private CancellationTokenSource? _cancellation;
    private Task _loops = Task.CompletedTask;
    private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IGitProvider? _provider;
    private DateTimeOffset? _lastRefreshed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStale))]
    private GitFailureViewModel? _failure;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPipelines))]
    [NotifyPropertyChangedFor(nameof(ShowReviewRequests))]
    [NotifyPropertyChangedFor(nameof(ShowMyChangeRequests))]
    [NotifyPropertyChangedFor(nameof(ShowSchedules))]
    private GitTab _selectedTab = GitTab.Pipelines;

    [ObservableProperty]
    private GitTerminology _terminology;

    [ObservableProperty]
    private string _providerSummary = string.Empty;

    [ObservableProperty]
    private string _ageText = string.Empty;

    [ObservableProperty]
    private string? _actionError;

    // When each problem was first seen, so that alerts can show how long it has lasted.
    private DateTimeOffset? _failingSince;
    private DateTimeOffset? _reviewsWaitingSince;

    public GitWidgetViewModel(
        IGitProviderFactory providerFactory,
        GitSettingsSource settingsSource,
        IOverlayState overlayState,
        IOverlayCommands overlayCommands,
        TimeProvider timeProvider,
        IMeerkatApp? app = null)
    {
        _app = app;
        _providerFactory = providerFactory;
        _settingsSource = settingsSource;
        _overlayState = overlayState;
        _overlayCommands = overlayCommands;
        _timeProvider = timeProvider;
        Terminology = GitTerminology.For(settingsSource.Current.Provider);
        Tabs =
        [
            new GitTabViewModel(GitTab.Pipelines) { IsSelected = true },
            new GitTabViewModel(GitTab.ReviewRequests),
            new GitTabViewModel(GitTab.MyChangeRequests),
            new GitTabViewModel(GitTab.Schedules) { IsVisible = false },
        ];
        ApplySettingsTexts();
    }

    public ObservableCollection<PipelineRowViewModel> Pipelines { get; } = [];

    public ObservableCollection<ChangeRequestRowViewModel> ReviewRequests { get; } = [];

    public ObservableCollection<ChangeRequestRowViewModel> MyChangeRequests { get; } = [];

    public ObservableCollection<ScheduleRowViewModel> Schedules { get; } = [];

    public IReadOnlyList<GitTabViewModel> Tabs { get; }

    /// <summary>Raised when <see cref="Status"/> or <see cref="Alerts"/> changed.</summary>
    public event EventHandler? StatusChanged;

    /// <summary>True while a failure hides whether the shown data is still current.</summary>
    public bool IsStale => Failure is not null;

    public bool ShowPipelines => SelectedTab == GitTab.Pipelines;

    public bool ShowReviewRequests => SelectedTab == GitTab.ReviewRequests;

    public bool ShowMyChangeRequests => SelectedTab == GitTab.MyChangeRequests;

    public bool ShowSchedules => SelectedTab == GitTab.Schedules;

    /// <summary>The widget's entry in the status bar; null while no provider is connected.</summary>
    public WidgetStatus? Status { get; private set; }

    public IReadOnlyList<WidgetAlert> Alerts { get; private set; } = [];

    public void Start()
    {
        if (_cancellation is not null)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        var cancellationToken = _cancellation.Token;

        _settingsSource.Changed += OnSettingsChanged;
        if (_app is not null)
        {
            _app.Reports.Changed += OnReportActionsChanged;
        }

        RebuildProvider();

        _loops = Task.WhenAll(RunPollingLoopAsync(cancellationToken), RunClockLoopAsync(cancellationToken));
    }

    public async Task StopAsync()
    {
        if (_cancellation is null)
        {
            return;
        }

        _settingsSource.Changed -= OnSettingsChanged;
        if (_app is not null)
        {
            _app.Reports.Changed -= OnReportActionsChanged;
        }

        await _cancellation.CancelAsync();
        await _loops;
        _cancellation.Dispose();
        _cancellation = null;
        _provider?.Dispose();
        _provider = null;
    }

    /// <summary>Loads everything once. Returns when the provider wants the next request at the earliest.</summary>
    public async Task<DateTimeOffset?> RefreshAsync(CancellationToken cancellationToken)
    {
        if (_provider is not { } provider)
        {
            // Creating the provider may have failed with a message of its own, e.g. for an invalid server URL.
            Failure ??= GitFailureViewModel.NotConfigured(Terminology);
            UpdateStatus();
            return null;
        }

        try
        {
            var settings = _settingsSource.Current;
            var runsTask = provider.ListPipelinesAsync(settings.Projects, settings.OnlyMyBranches, cancellationToken);
            var reviewsTask = provider.ListReviewRequestsAsync(cancellationToken);
            var mineTask = provider.ListMyChangeRequestsAsync(cancellationToken);
            var schedulesTask = provider.ListSchedulesAsync(settings.Projects, cancellationToken);
            await Task.WhenAll(runsTask, reviewsTask, mineTask, schedulesTask);

            // Stages explain everything that is not simply green, and are not worth a request otherwise.
            var runs = await runsTask;
            var stages = await Task.WhenAll(runs.Select(run =>
                run.Status is PipelineStatus.Success or PipelineStatus.Canceled || run.IsSettled
                    ? Task.FromResult<IReadOnlyList<PipelineStage>>([])
                    : provider.GetStagesAsync(run, cancellationToken)));

            var now = _timeProvider.GetLocalNow();
            Replace(Pipelines, runs.Select((run, index) => new PipelineRowViewModel(run, stages[index], Terminology, now)));
            Replace(ReviewRequests, (await reviewsTask).Select(request => new ChangeRequestRowViewModel(request, now)));
            Replace(MyChangeRequests, (await mineTask).Select(request => new ChangeRequestRowViewModel(request, now)));
            Replace(Schedules, (await schedulesTask).Select(schedule => new ScheduleRowViewModel(schedule, now)));

            _lastRefreshed = now;
            Failure = null;
            UpdateSummaries();
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            Failure = GitFailureViewModel.From(exception, Terminology, _lastRefreshed);
            UpdateStatus();
            return (exception as GitProviderException)?.RetryAt;
        }
    }

    /// <summary>What the widget offers in the action search, for the pipelines and reviews known right now.</summary>
    public IReadOnlyList<WidgetAction> Actions
    {
        get
        {
            var actions = new List<WidgetAction>();
            var pipeline = Terminology.PipelineSingular.ToLowerInvariant();
            if (Pipelines.MaxBy(row => row.Run.UpdatedAt) is { } latest)
            {
                actions.Add(new WidgetAction
                {
                    Id = "open-latest-pipeline",
                    Title = $"Open latest {pipeline}",
                    Hint = $"{latest.ProjectName} · {latest.Run.Ref}",
                    Run = (_, _) =>
                    {
                        OpenUrl(latest.Run.WebUrl);
                        return Task.FromResult(WidgetActionResult.Done);
                    },
                });
            }

            // The one that failed last comes first, as it is most likely the one the user is after.
            var failed = Pipelines.Where(row => row.IsFailed).OrderByDescending(row => row.Run.UpdatedAt).ToList();
            if (failed.Count > 0)
            {
                // With a single failure there is nothing to choose from, so the action asks for nothing.
                var hint = failed.Count == 1 ? $"{failed[0].ProjectName} · {failed[0].Run.Ref} · #{failed[0].Run.Number}" : $"{failed.Count} failed";
                Func<IReadOnlyList<WidgetActionTargetGroup>>? targets = failed.Count == 1 ? null : () => ListFailed(failed);
                PipelineRowViewModel? Find(WidgetActionTarget? target) =>
                    target is null ? failed[0] : failed.FirstOrDefault(row => GetTargetId(row) == target.Id);

                if (_provider is { } provider)
                {
                    actions.Add(new WidgetAction
                    {
                        Id = RetryActionId,
                        Title = $"Run failed {pipeline} again",
                        Hint = hint,
                        TargetPrompt = $"Choose a {pipeline} …",
                        Targets = targets,
                        Run = async (target, cancellationToken) =>
                        {
                            if (Find(target) is not { } row)
                            {
                                return WidgetActionResult.Failure($"{target?.Title ?? $"The {pipeline}"} is no longer there");
                            }

                            try
                            {
                                await provider.RetryAsync(row.Run, cancellationToken);
                            }
                            catch (Exception exception) when (exception is not OperationCanceledException)
                            {
                                return WidgetActionResult.Failure($"#{row.Run.Number} could not be run again", exception.Message);
                            }

                            _wake.TrySetResult();
                            return WidgetActionResult.Success($"#{row.Run.Number} of {row.ProjectName} runs again");
                        },
                    });
                }

                actions.Add(new WidgetAction
                {
                    Id = "open-failed-log",
                    Title = $"Open log of failed {pipeline}",
                    Hint = hint,
                    TargetPrompt = $"Choose a {pipeline} …",
                    Targets = targets,
                    Run = (target, _) =>
                    {
                        if (Find(target) is not { } row)
                        {
                            return Task.FromResult(WidgetActionResult.Failure($"{target?.Title ?? $"The {pipeline}"} is no longer there"));
                        }

                        // The log of the job that failed, where the provider tells which one that was.
                        OpenUrl(row.JobLogUrl);
                        return Task.FromResult(WidgetActionResult.Done);
                    },
                });
            }

            var failedSchedules = Schedules.Count(row => row.IsFailed);
            if (failedSchedules > 0)
            {
                actions.Add(new WidgetAction
                {
                    Id = ShowFailedSchedulesActionId,
                    Title = "Show failed schedules",
                    Hint = $"{failedSchedules} failed",
                    Run = (_, _) =>
                    {
                        SelectTab(Tabs.First(tab => tab.Tab == GitTab.Schedules));
                        _overlayCommands.ShowWidget(GitWidget.WidgetId);
                        return Task.FromResult(WidgetActionResult.Done);
                    },
                });
            }

            if (ReviewRequests.Count > 0)
            {
                actions.Add(new WidgetAction
                {
                    Id = "open-reviews",
                    Title = "Open reviews for me",
                    Hint = $"{ReviewRequests.Count} open",
                    Run = (_, _) =>
                    {
                        // One request is opened where it is reviewed; several are listed for choosing.
                        if (ReviewRequests is [var only])
                        {
                            OpenUrl(only.WebUrl);
                        }
                        else
                        {
                            SelectTab(Tabs.First(tab => tab.Tab == GitTab.ReviewRequests));
                            _overlayCommands.ShowWidget(GitWidget.WidgetId);
                        }

                        return Task.FromResult(WidgetActionResult.Done);
                    },
                });
            }

            return actions;
        }
    }

    [RelayCommand]
    private void Refresh() => _wake.TrySetResult();

    [RelayCommand]
    private void SelectTab(GitTabViewModel tab)
    {
        SelectedTab = tab.Tab;
        foreach (var candidate in Tabs)
        {
            candidate.IsSelected = candidate == tab;
        }
    }

    private static string GetTargetId(PipelineRowViewModel row) => $"{row.Run.Project.Id}/{row.Run.Id}";

    /// <summary>The failed pipelines as targets of an action, project by project.</summary>
    private static IReadOnlyList<WidgetActionTargetGroup> ListFailed(IReadOnlyList<PipelineRowViewModel> failed) =>
    [
        .. failed.GroupBy(row => row.ProjectName).Select(group => new WidgetActionTargetGroup(
            group.Key,
            [.. group.Select(row => new WidgetActionTarget(GetTargetId(row), row.RefText, $"#{row.Run.Number}", WidgetSeverity.Error))])),
    ];

    [RelayCommand]
    private void OpenUrl(string? url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var address))
        {
            _overlayCommands.OpenUrl(address);
        }
    }

    [RelayCommand]
    private async Task RetryAsync(PipelineRowViewModel pipeline)
    {
        if (_provider is not { } provider)
        {
            return;
        }

        try
        {
            await provider.RetryAsync(pipeline.Run, _cancellation?.Token ?? CancellationToken.None);
            ActionError = null;
            _wake.TrySetResult();
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped while the request was running.
        }
        catch (Exception exception)
        {
            ActionError = $"Retry failed: {exception.Message}";
        }
    }

    [RelayCommand]
    private void RenewToken()
    {
        if (_provider is { } provider)
        {
            _overlayCommands.OpenUrl(provider.TokenPageUrl);
        }
    }

    [RelayCommand]
    private void OpenSettings() => _overlayCommands.OpenSettings();

    private async Task RunPollingLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await WaitUntilVisibleAsync(cancellationToken);

                // Created before the refresh so a request arriving meanwhile is not lost.
                var wake = _wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var retryAt = await RefreshAsync(cancellationToken);

                var delay = _settingsSource.Current.Interval;
                if (retryAt is { } time && time - _timeProvider.GetUtcNow() > delay)
                {
                    delay = time - _timeProvider.GetUtcNow();
                }

                await Task.WhenAny(Task.Delay(delay, _timeProvider, cancellationToken), wake.Task);
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped.
        }
    }

    /// <summary>Keeps "6 min ago" style texts moving between refreshes.</summary>
    private async Task RunClockLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(ClockInterval, _timeProvider, cancellationToken);
                if (_overlayState.IsVisible)
                {
                    UpdateTimes();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped.
        }
    }

    private async Task WaitUntilVisibleAsync(CancellationToken cancellationToken)
    {
        while (!_overlayState.IsVisible)
        {
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnChanged(object? sender, EventArgs e) => changed.TrySetResult();

            _overlayState.Changed += OnChanged;
            try
            {
                // Re-check after subscribing so a change between the loop condition and the subscription is not missed.
                if (!_overlayState.IsVisible)
                {
                    await changed.Task.WaitAsync(cancellationToken);
                }
            }
            finally
            {
                _overlayState.Changed -= OnChanged;
            }
        }
    }

    private void RebuildProvider()
    {
        var settings = _settingsSource.Current;
        Terminology = GitTerminology.For(settings.Provider);
        ApplySettingsTexts();

        _provider?.Dispose();
        _provider = null;
        try
        {
            _provider = _providerFactory.Create(
                settings,
                _settingsSource.ReadToken(settings),
                _settingsSource.ReadCloudflareAccess(settings));
            Failure = _provider is null ? GitFailureViewModel.NotConfigured(Terminology) : null;
        }
        catch (Exception exception)
        {
            Failure = GitFailureViewModel.From(exception, Terminology, lastRefreshed: null);
        }

        UpdateStatus();
    }

    private void ApplySettingsTexts()
    {
        Tabs[0].Label = Terminology.PipelinesTitle;
        Tabs[1].Label = "Reviews for me";
        Tabs[2].Label = $"My {Terminology.ChangeRequestsAbbreviation}";
        Tabs[3].Label = "Schedules";
        UpdateSummaries();
    }

    private void UpdateSummaries()
    {
        ProviderSummary = $"{Terminology.ProviderName} · {Terminology.CountProjects(_settingsSource.Current.Projects.Count)}";
        Tabs[0].Count = Pipelines.Count;
        Tabs[1].Count = ReviewRequests.Count;
        Tabs[1].NeedsAttention = ReviewRequests.Count > 0;
        Tabs[2].Count = MyChangeRequests.Count;
        Tabs[3].Count = Schedules.Count;
        Tabs[3].NeedsAttention = Schedules.Any(row => row.IsFailed);

        // Most projects have no schedules, and an empty tab would only take room from the others.
        Tabs[3].IsVisible = Schedules.Count > 0;
        if (!Tabs[3].IsVisible && SelectedTab == GitTab.Schedules)
        {
            SelectTab(Tabs[0]);
        }

        UpdateTimes();
        UpdateStatus();
        ApplyReportActions();
    }

    /// <summary>Derives what the shell shows about this widget from the loaded data and the current failure.</summary>
    private void UpdateStatus()
    {
        var now = _timeProvider.GetLocalNow();
        var alerts = new List<WidgetAlert>();

        if (Failure is { AlertSeverity: { } severity } failure)
        {
            _failingSince ??= now;
            Status = new WidgetStatus(Terminology.PipelinesTitle, "–", severity);
            alerts.Add(new WidgetAlert(severity, failure.Title, failure.Message, _failingSince.Value));
        }
        else if (Failure is not null)
        {
            // Not connected yet: nothing to report, and nothing the user needs to be nagged about.
            _failingSince = null;
            Status = null;
        }
        else
        {
            _failingSince = null;

            // A settled failure is listed at most, and counts neither way.
            var counted = Pipelines.Where(row => !row.Run.IsSettled).ToList();
            var failed = counted.Where(row => row.IsFailed).ToList();

            // A scheduled run that is also the latest of its branch is in the list of pipelines already.
            var listed = counted.Select(row => (row.Run.Project.Id, row.Run.Id)).ToHashSet();
            var scheduled = Schedules
                .Where(row => row.Schedule is { IsActive: true, LastRun: { } run } && !listed.Contains((run.Project.Id, run.Id)))
                .ToList();
            var failedSchedules = scheduled.Where(row => row.IsFailed).ToList();

            var total = counted.Count + scheduled.Count;
            var failedTotal = failed.Count + failedSchedules.Count;
            Status = new WidgetStatus(
                Terminology.PipelinesTitle,
                $"{total - failedTotal}/{total}",
                failedTotal > 0 ? WidgetSeverity.Error : WidgetSeverity.Ok);

            if (failed.Count > 0)
            {
                var noun = failed.Count == 1 ? Terminology.PipelineSingular : Terminology.PipelinesTitle;
                var byProject = failed
                    .GroupBy(row => row.ProjectName)
                    .Select(group => failed.Count == 1 ? $"{group.Key} · {group.First().RefText}" : $"{group.Key} ({group.Count()})");
                alerts.Add(new WidgetAlert(
                    WidgetSeverity.Error,
                    $"{failed.Count} {noun.ToLowerInvariant()} failed",
                    string.Join(" · ", byProject),
                    failed.Min(row => row.Run.UpdatedAt))
                {
                    Action = _provider is null ? null : new WidgetAlertAction("Run again", RetryActionId),
                });
            }

            if (failedSchedules.Count > 0)
            {
                var noun = failedSchedules.Count == 1 ? Terminology.PipelineSingular : Terminology.PipelinesTitle;
                alerts.Add(new WidgetAlert(
                    WidgetSeverity.Error,
                    $"{failedSchedules.Count} scheduled {noun.ToLowerInvariant()} failed",
                    string.Join(" · ", failedSchedules.Select(row => $"{row.ProjectName} · {row.Name}")),
                    failedSchedules.Min(row => row.Schedule.LastRun!.UpdatedAt))
                {
                    // Opening a card leads to the page of the widget only; the button goes on to the schedules.
                    Action = new WidgetAlertAction("Show", ShowFailedSchedulesActionId),
                });
            }
        }

        if (Failure is null && ReviewRequests.Count > 0)
        {
            _reviewsWaitingSince ??= now;
            alerts.Add(new WidgetAlert(
                WidgetSeverity.Warning,
                ReviewRequests.Count == 1 ? "1 review waiting for you" : $"{ReviewRequests.Count} reviews waiting for you",
                string.Join(" · ", ReviewRequests.Select(request => request.Reference)),
                _reviewsWaitingSince.Value));
        }
        else if (Failure is null)
        {
            _reviewsWaitingSince = null;
        }

        Alerts = alerts;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateTimes()
    {
        var now = _timeProvider.GetLocalNow();
        AgeText = _lastRefreshed is { } refreshed ? $"{RelativeTime.Format(now - refreshed)} ago" : string.Empty;
        foreach (var pipeline in Pipelines)
        {
            pipeline.UpdateTime(now);
        }

        foreach (var changeRequest in ReviewRequests.Concat(MyChangeRequests))
        {
            changeRequest.UpdateTime(now);
        }

        foreach (var schedule in Schedules)
        {
            schedule.UpdateTime(now);
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // A different provider, server or project list invalidates everything on screen.
        Pipelines.Clear();
        ReviewRequests.Clear();
        MyChangeRequests.Clear();
        Schedules.Clear();
        _lastRefreshed = null;
        RebuildProvider();
        _wake.TrySetResult();
    }

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        collection.Clear();
        foreach (var item in items)
        {
            collection.Add(item);
        }
    }
}

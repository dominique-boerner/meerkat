using Meerkat.Abstractions;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Git.ViewModels;

namespace Meerkat.Tests.Git;

/// <summary>What the Git widget lets other widgets read.</summary>
public sealed class GitReportsTests : IAsyncLifetime
{
    private static readonly GitProject Core = new("1", "shop/shop-core");

    private readonly FakeGitProviderFactory _factory = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly List<GitWidgetViewModel> _started = [];

    private FakeGitProvider GitLab => _factory.Providers[GitProviderKind.GitLab];

    [Fact]
    public void Widget_SaysWhatItSharesAndListsTheReportsOfItsViewModel()
    {
        var viewModel = CreateViewModel(token: "secret");
        IOverlayWidget widget = new GitWidget(viewModel, new GitSettingsPage(new GitSettingsSource(_settingsStore, _secrets), _factory));

        Assert.Equal(GitWidgetViewModel.ReportsDescription, widget.ReportsDescription);
        Assert.Empty(widget.Reports);
    }

    [Fact]
    public async Task WithoutToken_ThereIsNothingToRead()
    {
        var viewModel = CreateViewModel(token: null);

        await RefreshAsync(viewModel);

        Assert.Empty(viewModel.Reports);
    }

    [Fact]
    public async Task Reports_ListAFailedPipelineFirstAndAllOfThemLast_WithoutARequest()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.AddRange(
        [
            Run("11", "feature/import", PipelineStatus.Failed, now.AddMinutes(-6)),
            Run("12", "main", PipelineStatus.Success, now.AddMinutes(-4)),
        ]);
        var viewModel = CreateViewModel(token: "secret");

        await RefreshAsync(viewModel);
        var reports = viewModel.Reports;

        Assert.Equal(["pipeline:1/11", "pipelines"], reports.Select(report => report.Id));
        Assert.Equal("Failed pipeline · shop-core · feature/import · #11", reports[0].Title);
        Assert.Equal(WidgetSeverity.Error, reports[0].Severity);
        Assert.Equal(now.AddMinutes(-6).AddSeconds(-1), reports[0].Since);
        Assert.Equal("Pipelines · 1 of 2 not failed", reports[1].Title);
        Assert.Equal(WidgetSeverity.Ok, reports[1].Severity);

        // Listing the reports is cheap; a log is only fetched when its report is read.
        Assert.Empty(GitLab.LogRequests);
    }

    [Fact]
    public async Task Read_OfAFailedPipeline_SaysWhereItFailedAndShowsTheEndOfTheLog()
    {
        var failedAt = new DateTimeOffset(2026, 12, 2, 13, 55, 1, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2)));
        GitLab.Runs.Add(Run("11", "feature/import", PipelineStatus.Failed, failedAt));
        GitLab.Stages["11"] = [new("build", PipelineStatus.Success, null), new("test", PipelineStatus.Failed, "https://git.example.com/job/1"), new("package", PipelineStatus.Canceled, null)];
        GitLab.FailedJobs["11"] = [new FailedJob("test · unit", "npm ERR! code ENOSPC\nnpm ERR! ENOSPC: no space left on device, write")];
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var text = await viewModel.Reports[0].Read(CancellationToken.None);

        Assert.Equal(
            """
            Pipeline #11 of shop/shop-core on feature/import failed on GitLab.
            Last change: 2026-12-02 13:55

            Stages: build successful · test failed · package not run

            Jobs that failed:
            - test · unit

            Job test · unit, the end of its log:
              npm ERR! code ENOSPC
              npm ERR! ENOSPC: no space left on device, write
            """.ReplaceLineEndings(),
            text.ReplaceLineEndings());

        // The sections share what was fetched: the logs are asked for once.
        Assert.Equal(["11"], GitLab.LogRequests);
    }

    [Fact]
    public async Task AFailedPipeline_IsReadInSections_AndAReaderMayLeaveTheLogsOut()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        GitLab.Stages["11"] = [new("test", PipelineStatus.Failed, null)];
        GitLab.FailedJobs["11"] =
        [
            new FailedJob("test · unit", "Cleaning up\nERROR: Job failed: exit code 1") { Reason = "script failure", Errors = "OrderTests > imports FAILED\n…\n1 test failed" },
        ];
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);
        var report = viewModel.Reports[0];

        Assert.Equal(
            [GitWidgetViewModel.SummarySection, GitWidgetViewModel.StagesSection, GitWidgetViewModel.JobsSection, GitWidgetViewModel.LogSection, GitWidgetViewModel.LogErrorsSection],
            report.Sections.Select(section => section.Id));
        Assert.All(report.Sections, section => Assert.NotEmpty(section.Title));

        var withoutLogs = await WidgetReport.ReadSectionsAsync(
            report.Sections.Where(section => section.Id is not (GitWidgetViewModel.LogSection or GitWidgetViewModel.LogErrorsSection)),
            CancellationToken.None);
        var errors = await report.Sections.Single(section => section.Id == GitWidgetViewModel.LogErrorsSection).Read(CancellationToken.None);

        Assert.EndsWith(
            """
            Stages: test failed

            Jobs that failed:
            - test · unit (script failure)
            """.ReplaceLineEndings(),
            withoutLogs.ReplaceLineEndings());
        Assert.Equal(
            """
            Job test · unit, lines further up in its log that speak of an error (… stands for lines left out):
              OrderTests > imports FAILED
              …
              1 test failed
            """.ReplaceLineEndings(),
            errors.ReplaceLineEndings());
        Assert.EndsWith(errors, await report.Read(CancellationToken.None));
    }

    [Fact]
    public async Task Read_AfterAReaderGaveUp_AsksAgain()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        GitLab.FailedJobs["11"] = [new FailedJob("test · unit", "boom")];
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);
        var report = viewModel.Reports[0];
        GitLab.LogFailure = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => report.Read(CancellationToken.None));
        GitLab.LogFailure = null;

        Assert.EndsWith("  boom", await report.Read(CancellationToken.None));
    }

    [Fact]
    public async Task Read_WhenTheLogMayNotBeRead_StillSaysWhatIsKnown()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        GitLab.Stages["11"] = [new("test", PipelineStatus.Failed, null)];
        GitLab.LogFailure = new GitProviderException(GitFailureKind.Other, "GitLab responded with 403. The access token may lack the required scope.");
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var text = await viewModel.Reports[0].Read(CancellationToken.None);

        Assert.Contains("Stages: test failed", text);
        Assert.EndsWith("The jobs that failed and their logs could not be read: GitLab responded with 403. The access token may lack the required scope.", text);
    }

    [Fact]
    public async Task Read_WhenNoJobIsNamed_SaysSo()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var text = await viewModel.Reports[0].Read(CancellationToken.None);

        Assert.EndsWith("GitLab names no job that failed.", text);
    }

    [Fact]
    public async Task Read_OfAJobWithoutALog_SaysSo()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        GitLab.FailedJobs["11"] = [new FailedJob("build · image", string.Empty)];
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var text = await viewModel.Reports[0].Read(CancellationToken.None);

        Assert.EndsWith("- build · image: It wrote no log.", text);
    }

    [Fact]
    public async Task Read_OfAJobThatStartedAPipelineThatCannotBeRead_SaysWhatIsMissing()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        GitLab.FailedJobs["11"] = [new FailedJob("deploy · portal", string.Empty, "The pipeline it started could not be read: GitLab responded with 403.")];
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var text = await viewModel.Reports[0].Read(CancellationToken.None);

        Assert.EndsWith("- deploy · portal: The pipeline it started could not be read: GitLab responded with 403.", text);
    }

    [Fact]
    public async Task Read_OfTheOverview_ListsEveryPipelineWithItsState()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.AddRange(
        [
            Run("12", "main", PipelineStatus.Running, now),
            Run("13", "release/4.2", PipelineStatus.Waiting, now.AddHours(-2)),
        ]);
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var overview = Assert.Single(viewModel.Reports);
        var lines = (await overview.Read(CancellationToken.None)).ReplaceLineEndings("\n").Split('\n');

        Assert.Equal("Pipelines on GitLab, the latest of each branch:", lines[0]);
        Assert.StartsWith("- shop/shop-core · main · #12: running, last change ", lines[1]);
        Assert.StartsWith("- shop/shop-core · release/4.2 · #13: waiting, last change ", lines[2]);
    }

    [Fact]
    public async Task Reports_NameAScheduledPipelineThatFailed_AndReadItsStagesOnRequest()
    {
        var now = DateTimeOffset.Now;
        var nightly = Run("31", "main", PipelineStatus.Failed, now.AddHours(-5));
        GitLab.Runs.Add(Run("12", "main", PipelineStatus.Success, now));
        GitLab.Schedules.Add(new PipelineSchedule(Core, "5", "Nightly build", "main", IsActive: true, now.AddHours(19), nightly, "https://git.example.com/schedules"));
        GitLab.Stages["31"] = [new("test", PipelineStatus.Failed, null)];
        GitLab.FailedJobs["31"] = [new FailedJob("test · e2e", "timeout")];
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var report = viewModel.Reports[0];
        var text = await report.Read(CancellationToken.None);

        Assert.Equal("pipeline:1/31", report.Id);
        Assert.Equal("Failed scheduled pipeline · shop-core · Nightly build", report.Title);
        Assert.Contains("It was started by the schedule \"Nightly build\".", text);
        Assert.Contains("Stages: test failed", text);
        Assert.EndsWith("  timeout", text);
    }

    [Fact]
    public async Task Reports_OfAProviderThatCannotBeReached_SayOnlyThat()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);
        GitLab.Failure = new GitProviderException(GitFailureKind.Unreachable, "No such host is known.");

        await RefreshAsync(viewModel);
        var report = Assert.Single(viewModel.Reports);

        // What was loaded before is out of date and is not handed on as if it were current.
        Assert.Equal("connection", report.Id);
        Assert.Equal(viewModel.Failure!.Title, report.Title);
        Assert.Equal(viewModel.Failure.AlertSeverity, report.Severity);
        Assert.Contains("No such host is known.", await report.Read(CancellationToken.None));
    }

    [Fact]
    public async Task AFailureOfAMergedBranch_IsNotReportedAndTheOverviewSaysItIsMerged()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.AddRange(
        [
            Run("11", "feature/import", PipelineStatus.Failed, now.AddMinutes(-6)) with { IsMerged = true },
            Run("12", "main", PipelineStatus.Success, now.AddMinutes(-4)),
        ]);
        var viewModel = CreateViewModel(token: "secret");
        await RefreshAsync(viewModel);

        var overview = Assert.Single(viewModel.Reports);
        var text = await overview.Read(CancellationToken.None);

        Assert.Equal("Pipelines · 1 of 1 not failed", overview.Title);
        Assert.Contains("- shop/shop-core · feature/import · #11: failed, merged since, last change ", text);
    }

    [Fact]
    public async Task AFailedScheduleOnAMergedBranch_IsStillReported()
    {
        var run = Run("31", "release/4.2", PipelineStatus.Failed, DateTimeOffset.Now.AddHours(-5));
        GitLab.Runs.Add(run with { IsMerged = true });
        GitLab.Schedules.Add(new PipelineSchedule(Core, "5", "Nightly build", "release/4.2", IsActive: true, null, run, "https://git.example.com/schedules"));
        var viewModel = CreateViewModel(token: "secret");

        await RefreshAsync(viewModel);

        Assert.Equal(["pipeline:1/31"], viewModel.Reports.Select(report => report.Id));
        Assert.Equal("Failed scheduled pipeline · shop-core · Nightly build", viewModel.Reports[0].Title);
    }

    [Fact]
    public async Task AScheduleThatIsSwitchedOff_IsNotReported()
    {
        var run = Run("31", "main", PipelineStatus.Failed, DateTimeOffset.Now.AddHours(-5));
        GitLab.Schedules.Add(new PipelineSchedule(Core, "5", "Old import", "main", IsActive: false, null, run, "https://git.example.com/schedules"));
        var viewModel = CreateViewModel(token: "secret");

        await RefreshAsync(viewModel);

        Assert.Empty(viewModel.Reports);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var viewModel in _started)
        {
            await viewModel.StopAsync();
        }
    }

    /// <summary>Loads once and leaves the widget running: a report is read while it is, as the shell asks no other.</summary>
    private async Task RefreshAsync(GitWidgetViewModel viewModel)
    {
        if (!_started.Contains(viewModel))
        {
            _started.Add(viewModel);
            viewModel.Start();
        }

        await viewModel.RefreshAsync(CancellationToken.None);
    }

    private static PipelineRun Run(string id, string branch, PipelineStatus status, DateTimeOffset time) =>
        new(Core, id, $"#{id}", branch, WorkflowName: null, status, time.AddSeconds(-1), time.AddSeconds(-1), $"https://git.example.com/p/{id}");

    private GitWidgetViewModel CreateViewModel(string? token)
    {
        var settings = new GitWidgetSettings { Projects = [Core] };
        _settingsStore.Save(GitWidget.WidgetId, settings);
        if (token is not null)
        {
            _secrets.Write(settings.SecretKey, token);
        }

        return new GitWidgetViewModel(
            _factory,
            new GitSettingsSource(_settingsStore, _secrets),
            new FakeOverlayState(),
            new FakeOverlayCommands(),
            TimeProvider.System);
    }
}

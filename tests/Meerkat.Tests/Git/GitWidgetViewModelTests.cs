using Meerkat.Abstractions;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Git.ViewModels;

namespace Meerkat.Tests.Git;

public class GitWidgetViewModelTests
{
    private static readonly GitProject Core = new("1", "shop/shop-core");

    private readonly FakeGitProviderFactory _factory = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly FakeOverlayState _overlayState = new();
    private readonly FakeOverlayCommands _overlayCommands = new();

    private FakeGitProvider GitLab => _factory.Providers[GitProviderKind.GitLab];

    [Fact]
    public async Task WithoutToken_AsksToConnectTheProvider()
    {
        var viewModel = CreateViewModel(new GitWidgetSettings(), token: null);
        viewModel.Start();

        await viewModel.RefreshAsync(CancellationToken.None);
        await viewModel.StopAsync();

        Assert.NotNull(viewModel.Failure);
        Assert.Equal("Connect GitLab", viewModel.Failure.Title);
        Assert.True(viewModel.Failure.CanOpenSettings);
        Assert.False(viewModel.Failure.CanRenewToken);

        // Not being set up yet is no problem worth reporting.
        Assert.Null(viewModel.Status);
        Assert.Empty(viewModel.Alerts);
    }

    [Fact]
    public async Task Refresh_DescribesEveryPipelineStateAndCountsTheTabs()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.AddRange(
        [
            Run("11", "feature/import", PipelineStatus.Failed, now.AddMinutes(-6)),
            Run("12", "main", PipelineStatus.Running, now.AddMinutes(-4)),
            Run("13", "release/4.2", PipelineStatus.Waiting, now.AddHours(-2)),
            Run("14", "docs", PipelineStatus.Success, now.AddDays(-3)),
        ]);
        GitLab.Stages["11"] = [new("build", PipelineStatus.Success, null), new("test", PipelineStatus.Failed, "https://git.example.com/job/1")];
        GitLab.Stages["12"] = [new("build", PipelineStatus.Success, null), new("test", PipelineStatus.Running, null), new("package", PipelineStatus.Canceled, null)];
        GitLab.Stages["13"] = [new("build", PipelineStatus.Success, null), new("deploy", PipelineStatus.Waiting, null)];
        GitLab.ReviewRequests.Add(new ChangeRequest("shop/shop-core", "!12", "Validate order numbers", "Robin", now.AddMinutes(-35), "https://git.example.com/mr/12"));
        GitLab.ReviewRequests.Add(new ChangeRequest("shop/shop-core", "!13", "Second", "Kim", now, "https://git.example.com/mr/13"));
        var viewModel = CreateViewModel(new GitWidgetSettings { Projects = [Core] }, token: "secret");
        viewModel.Start();

        await viewModel.RefreshAsync(CancellationToken.None);
        await viewModel.StopAsync();

        Assert.Null(viewModel.Failure);
        Assert.Equal(["failed", "running · 1/3", "waiting · deploy", "successful"], viewModel.Pipelines.Select(row => row.StatusText));
        Assert.Equal(["6 min ago", "for 4 min", "2 h ago", "3 d ago"], viewModel.Pipelines.Select(row => row.TimeText));
        Assert.Equal("shop-core", viewModel.Pipelines[0].ProjectName);
        Assert.Equal("Failed in test · Pipeline #11 · 6 min ago", viewModel.Pipelines[0].DetailText);
        Assert.Equal("https://git.example.com/job/1", viewModel.Pipelines[0].JobLogUrl);

        // Green pipelines need no explanation, so their stages are not requested.
        Assert.Equal(["11", "12", "13"], GitLab.StageRequests);

        Assert.Equal(["Pipelines", "Reviews for me", "My MRs", "Schedules"], viewModel.Tabs.Select(tab => tab.Label));
        Assert.Equal([4, 2, 0, 0], viewModel.Tabs.Select(tab => tab.Count));

        // Without schedules there is no tab for them.
        Assert.Equal([true, true, true, false], viewModel.Tabs.Select(tab => tab.IsVisible));
        Assert.True(viewModel.Tabs[1].NeedsAttention);
        Assert.Equal("GitLab · 1 project", viewModel.ProviderSummary);

        Assert.Equal(new WidgetStatus("Pipelines", "3/4", WidgetSeverity.Error), viewModel.Status);
        Assert.Equal(2, viewModel.Alerts.Count);
        Assert.Equal(WidgetSeverity.Error, viewModel.Alerts[0].Severity);
        Assert.Equal("1 pipeline failed", viewModel.Alerts[0].Title);
        Assert.Equal(new WidgetAlertAction("Run again", "retry-failed-pipeline"), viewModel.Alerts[0].Action);
        Assert.Equal("shop-core · feature/import", viewModel.Alerts[0].Detail);
        Assert.Equal(WidgetSeverity.Warning, viewModel.Alerts[1].Severity);
        Assert.Equal("2 reviews waiting for you", viewModel.Alerts[1].Title);
        Assert.Equal("!12 · !13", viewModel.Alerts[1].Detail);
    }

    [Fact]
    public async Task WithOneFailedPipeline_TheActionsAskForNothing()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(new PipelineRun(Core, "21", "21", "main", null, PipelineStatus.Failed, now.AddMinutes(-2), now.AddMinutes(-3), "https://git.example.com/p/21"));
        GitLab.Stages["21"] = [new("test", PipelineStatus.Failed, "https://git.example.com/job/21")];
        var viewModel = await LoadAsync();

        var retry = viewModel.Actions.Single(action => action.Id == "retry-failed-pipeline");
        var log = viewModel.Actions.Single(action => action.Id == "open-failed-log");

        Assert.Null(retry.Targets);
        Assert.Null(log.Targets);
        Assert.Equal("shop-core · main · #21", retry.Hint);
        Assert.Equal(WidgetActionResult.Success("#21 of shop-core runs again"), await retry.Run(null, CancellationToken.None));
        Assert.Equal(["21"], GitLab.Retried);

        await log.Run(null, CancellationToken.None);

        Assert.Equal("https://git.example.com/job/21", Assert.Single(_overlayCommands.OpenedUrls).ToString());
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task WithSeveralFailedPipelines_TheActionsAskWhichOne()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(new PipelineRun(Core, "21", "21", "main", null, PipelineStatus.Failed, now.AddMinutes(-9), now.AddMinutes(-10), "https://git.example.com/p/21"));
        GitLab.Runs.Add(new PipelineRun(Core, "22", "22", "feature/import", null, PipelineStatus.Failed, now.AddMinutes(-2), now.AddMinutes(-3), "https://git.example.com/p/22"));
        GitLab.Runs.Add(new PipelineRun(Core, "23", "23", "release", null, PipelineStatus.Success, now, now, "https://git.example.com/p/23"));
        var viewModel = await LoadAsync();

        var retry = viewModel.Actions.Single(action => action.Id == "retry-failed-pipeline");
        var log = viewModel.Actions.Single(action => action.Id == "open-failed-log");

        Assert.Equal("2 failed", retry.Hint);
        var group = Assert.Single(retry.Targets!());
        Assert.Equal("shop-core", group.Title);

        // The one that failed last comes first.
        Assert.Equal(
            [
                new WidgetActionTarget("1/22", "feature/import", "#22", WidgetSeverity.Error),
                new WidgetActionTarget("1/21", "main", "#21", WidgetSeverity.Error),
            ],
            group.Targets);

        await retry.Run(group.Targets[1], CancellationToken.None);
        Assert.Equal(["21"], GitLab.Retried);

        // Without a job to point at, the log is the page of the pipeline.
        await log.Run(group.Targets[0], CancellationToken.None);
        Assert.Equal("https://git.example.com/p/22", Assert.Single(_overlayCommands.OpenedUrls).ToString());

        var gone = await retry.Run(new WidgetActionTarget("1/99", "hotfix"), CancellationToken.None);
        Assert.Equal(WidgetActionResult.Failure("hotfix is no longer there"), gone);

        // The card does not choose for the user; it leaves that to the search it opens.
        Assert.Equal(new WidgetAlertAction("Run again", "retry-failed-pipeline"), viewModel.Alerts[0].Action);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task Schedules_ShowTheirLastRunAndReportTheFailedOnes()
    {
        var now = DateTimeOffset.Now;
        var onMain = Run("41", "main", PipelineStatus.Failed, now.AddMinutes(-5));
        GitLab.Runs.Add(onMain);
        GitLab.Schedules.AddRange(
        [
            Schedule("1", "Nightly build", Run("31", "main", PipelineStatus.Failed, now.AddHours(-7)), now.AddHours(17).AddMinutes(1)),
            Schedule("2", "Smoke test", onMain, now.AddMinutes(56)),
            Schedule("3", "Dependency check", Run("32", "main", PipelineStatus.Success, now.AddDays(-3)), now.AddDays(4).AddMinutes(1)),
            Schedule("4", "Cleanup", lastRun: null, nextRunAt: null) with { IsActive = false },
        ]);
        var viewModel = await LoadAsync();

        Assert.Equal(["failed", "failed", "successful", "not run yet"], viewModel.Schedules.Select(row => row.StatusText));
        Assert.Equal(["7 h ago", "5 min ago", "3 d ago", string.Empty], viewModel.Schedules.Select(row => row.TimeText));
        Assert.Equal(["main · next in 17 h", "main · next in 55 min", "main · next in 4 d", "main · inactive"], viewModel.Schedules.Select(row => row.DetailText));
        Assert.Equal("shop-core", viewModel.Schedules[0].ProjectName);
        Assert.Equal("https://git.example.com/p/31", viewModel.Schedules[0].WebUrl);

        // Without a run, the page of the schedule is what there is to open.
        Assert.Equal("https://git.example.com/schedules", viewModel.Schedules[3].WebUrl);

        Assert.True(viewModel.Tabs[3].IsVisible);
        Assert.Equal(4, viewModel.Tabs[3].Count);

        // The run that is also the latest on its branch is counted and reported once, as a pipeline.
        Assert.Equal(new WidgetStatus("Pipelines", "1/3", WidgetSeverity.Error), viewModel.Status);
        Assert.Equal(["1 pipeline failed", "1 scheduled pipeline failed"], viewModel.Alerts.Select(alert => alert.Title));
        Assert.Equal("shop-core · Nightly build", viewModel.Alerts[1].Detail);
        Assert.Equal(WidgetSeverity.Error, viewModel.Alerts[1].Severity);

        // When the last schedule is gone, so is the tab that was showing it.
        viewModel.SelectTabCommand.Execute(viewModel.Tabs[3]);
        Assert.True(viewModel.ShowSchedules);
        GitLab.Schedules.Clear();
        await viewModel.RefreshAsync(CancellationToken.None);

        Assert.False(viewModel.Tabs[3].IsVisible);
        Assert.True(viewModel.ShowPipelines);
        Assert.True(viewModel.Tabs[0].IsSelected);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AFailedScheduledRun_MarksItsTabAndItsCardLeadsThere()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(Run("41", "main", PipelineStatus.Success, now));
        GitLab.Schedules.Add(Schedule("1", "Nightly build", Run("31", "main", PipelineStatus.Failed, now.AddHours(-7)), now.AddHours(17)));
        var viewModel = await LoadAsync();

        Assert.True(viewModel.Tabs[3].NeedsAttention);
        var alert = Assert.Single(viewModel.Alerts);
        Assert.Equal(new WidgetAlertAction("Show", "show-failed-schedules"), alert.Action);
        var action = viewModel.Actions.Single(found => found.Id == alert.Action!.ActionId);
        Assert.Null(action.Targets);
        Assert.Equal("1 failed", action.Hint);

        var result = await action.Run(null, CancellationToken.None);

        Assert.Same(WidgetActionResult.Done, result);
        Assert.True(viewModel.ShowSchedules);
        Assert.True(viewModel.Tabs[3].IsSelected);
        Assert.Equal([GitWidget.WidgetId], _overlayCommands.ShownWidgets);

        // The mark goes with the failure.
        GitLab.Schedules[0] = Schedule("1", "Nightly build", Run("32", "main", PipelineStatus.Success, now), now.AddHours(24));
        await viewModel.RefreshAsync(CancellationToken.None);

        Assert.False(viewModel.Tabs[3].NeedsAttention);
        Assert.Empty(viewModel.Alerts);
        Assert.DoesNotContain(viewModel.Actions, found => found.Id == "show-failed-schedules");
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task SchedulesThatAreSwitchedOff_NeitherCountNorAlarm()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(Run("41", "main", PipelineStatus.Success, now));
        GitLab.Schedules.AddRange(
        [
            Schedule("1", "Old import", Run("31", "main", PipelineStatus.Failed, now.AddDays(-30)), null) with { IsActive = false },
            Schedule("2", "Old export", Run("32", "main", PipelineStatus.Success, now.AddDays(-30)), null) with { IsActive = false },
        ]);
        var viewModel = await LoadAsync();

        Assert.Equal(new WidgetStatus("Pipelines", "1/1", WidgetSeverity.Ok), viewModel.Status);
        Assert.Empty(viewModel.Alerts);
        Assert.False(viewModel.Tabs[3].NeedsAttention);
        Assert.DoesNotContain(viewModel.Actions, found => found.Id == "show-failed-schedules");

        // They stay listed, with what their last run did, but drawn as at rest.
        Assert.Equal(2, viewModel.Tabs[3].Count);
        Assert.Equal(["main · inactive", "main · inactive"], viewModel.Schedules.Select(row => row.DetailText));
        Assert.Equal(["failed", "successful"], viewModel.Schedules.Select(row => row.StatusText));
        Assert.All(viewModel.Schedules, row => Assert.Equal(PipelineStatus.Canceled, row.Status));
        Assert.All(viewModel.Schedules, row => Assert.False(row.IsFailed));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AFailureOfAMergedBranch_IsListedAtRestAndNeitherCountsNorAlarms()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(Run("51", "fix/import", PipelineStatus.Failed, now.AddMinutes(-3)) with { IsMerged = true });
        GitLab.Runs.Add(Run("52", "main", PipelineStatus.Success, now));
        var viewModel = await LoadAsync();

        var merged = viewModel.Pipelines[0];
        Assert.Equal("failed · merged", merged.StatusText);
        Assert.Equal(PipelineStatus.Canceled, merged.Status);
        Assert.False(merged.IsFailed);
        Assert.Empty(GitLab.StageRequests);
        Assert.Equal(new WidgetStatus("Pipelines", "1/1", WidgetSeverity.Ok), viewModel.Status);
        Assert.Empty(viewModel.Alerts);
        Assert.DoesNotContain(viewModel.Actions, action => action.Id is "retry-failed-pipeline" or "open-failed-log");
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ASupersededFailureOfATag_IsListedAtRestAndNeitherCountsNorAlarms()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(Run("51", "v1.15.0", PipelineStatus.Failed, now.AddMinutes(-3)) with { IsSuperseded = true });
        GitLab.Runs.Add(Run("52", "v1.16.0", PipelineStatus.Success, now));
        var viewModel = await LoadAsync();

        var superseded = viewModel.Pipelines[0];
        Assert.Equal("failed · superseded", superseded.StatusText);
        Assert.Equal(PipelineStatus.Canceled, superseded.Status);
        Assert.False(superseded.IsFailed);
        Assert.Empty(GitLab.StageRequests);
        Assert.Equal(new WidgetStatus("Pipelines", "1/1", WidgetSeverity.Ok), viewModel.Status);
        Assert.Empty(viewModel.Alerts);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AnActiveScheduleThatFailedOnAMergedBranch_StillCounts()
    {
        var now = DateTimeOffset.Now;
        var run = Run("61", "stable", PipelineStatus.Failed, now.AddMinutes(-3)) with { IsMerged = true };
        GitLab.Runs.Add(run);
        GitLab.Schedules.Add(Schedule("1", "Nightly build", run with { IsMerged = false }, now.AddHours(1)));
        var viewModel = await LoadAsync();

        Assert.Equal(new WidgetStatus("Pipelines", "0/1", WidgetSeverity.Error), viewModel.Status);
        Assert.Equal("1 scheduled pipeline failed", Assert.Single(viewModel.Alerts).Title);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task EveryListedFailure_IsCounted()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.AddRange(Enumerable.Range(1, 12).Select(id => Run($"{id}", $"feature-{id}", PipelineStatus.Failed, now.AddMinutes(-id))));
        var viewModel = await LoadAsync();

        Assert.Equal(12, viewModel.Tabs[0].Count);
        Assert.Equal(new WidgetStatus("Pipelines", "0/12", WidgetSeverity.Error), viewModel.Status);
        Assert.Equal("12 pipelines failed", Assert.Single(viewModel.Alerts).Title);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task GitHub_UsesItsOwnVocabularyOnTheSameLayout()
    {
        var settings = new GitWidgetSettings { Provider = GitProviderKind.GitHub, ServerUrl = GitWidgetSettings.DefaultGitHubUrl };
        _factory.Providers[GitProviderKind.GitHub].Runs.Add(
            new PipelineRun(new GitProject("acme/shop", "acme/shop"), "9", "#41", "main", "CI", PipelineStatus.Failed, DateTimeOffset.Now, null, "https://github.com/acme/shop/actions/runs/9"));
        var viewModel = CreateViewModel(settings, token: "secret");
        viewModel.Start();

        await viewModel.RefreshAsync(CancellationToken.None);
        await viewModel.StopAsync();

        Assert.Equal(["Workflow runs", "Reviews for me", "My PRs", "Schedules"], viewModel.Tabs.Select(tab => tab.Label));
        Assert.Equal("GitHub · 0 repositories", viewModel.ProviderSummary);
        var row = Assert.Single(viewModel.Pipelines);
        Assert.Equal("main · CI", row.RefText);
        Assert.StartsWith("Failed · Workflow run #41", row.DetailText);
        Assert.Equal("https://github.com/acme/shop/actions/runs/9", row.JobLogUrl);
    }

    [Fact]
    public async Task RejectedToken_KeepsTheLastDataAndOffersToRenewIt()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Success, DateTimeOffset.Now));
        var viewModel = CreateViewModel(new GitWidgetSettings { Projects = [Core] }, token: "secret");
        viewModel.Start();
        await viewModel.RefreshAsync(CancellationToken.None);

        GitLab.Failure = new GitProviderException(GitFailureKind.Unauthorized, "GitLab responded with 401.");
        await viewModel.RefreshAsync(CancellationToken.None);
        viewModel.RenewTokenCommand.Execute(null);
        await viewModel.StopAsync();

        Assert.NotNull(viewModel.Failure);
        Assert.Equal("Access token expired or invalid", viewModel.Failure.Title);
        Assert.StartsWith("GitLab responded with 401. The last data from ", viewModel.Failure.Message);
        Assert.True(viewModel.Failure.CanRenewToken);
        Assert.True(viewModel.IsStale);
        Assert.Single(viewModel.Pipelines);
        Assert.Equal([GitLab.TokenPageUrl], _overlayCommands.OpenedUrls);
        Assert.Equal(new WidgetStatus("Pipelines", "–", WidgetSeverity.Error), viewModel.Status);
        Assert.Equal("Access token expired or invalid", Assert.Single(viewModel.Alerts).Title);
    }

    [Fact]
    public async Task RateLimit_PausesUntilTheProviderAcceptsRequestsAgain()
    {
        var retryAt = DateTimeOffset.Now.AddMinutes(20);
        GitLab.Failure = new GitProviderException(GitFailureKind.RateLimited, "GitLab responded with 429.", retryAt);
        var viewModel = CreateViewModel(new GitWidgetSettings(), token: "secret");
        viewModel.Start();

        var nextAttempt = await viewModel.RefreshAsync(CancellationToken.None);
        await viewModel.StopAsync();

        Assert.Equal(retryAt, nextAttempt);
        Assert.Equal("GitLab: rate limit reached", viewModel.Failure?.Title);
        Assert.Contains($"Next refresh at {retryAt:HH:mm}", viewModel.Failure?.Message);
        Assert.False(viewModel.Failure?.CanOpenSettings);

        // A rate limit resolves itself, so it is a hint and not an alarm.
        Assert.Equal(WidgetSeverity.Warning, viewModel.Status?.Severity);
        Assert.Equal(WidgetSeverity.Warning, Assert.Single(viewModel.Alerts).Severity);
    }

    [Fact]
    public async Task Commands_OpenLinksRetryPipelinesAndSwitchTabs()
    {
        GitLab.Runs.Add(Run("11", "main", PipelineStatus.Failed, DateTimeOffset.Now));
        var viewModel = CreateViewModel(new GitWidgetSettings { Projects = [Core] }, token: "secret");
        viewModel.Start();
        await viewModel.RefreshAsync(CancellationToken.None);

        viewModel.OpenUrlCommand.Execute("https://git.example.com/p/11");
        viewModel.OpenUrlCommand.Execute("not a link");
        await viewModel.RetryCommand.ExecuteAsync(viewModel.Pipelines[0]);
        viewModel.SelectTabCommand.Execute(viewModel.Tabs[2]);
        await viewModel.StopAsync();

        Assert.Equal([new Uri("https://git.example.com/p/11")], _overlayCommands.OpenedUrls);
        Assert.Equal(["11"], GitLab.Retried);
        Assert.Equal([false, false, true, false], viewModel.Tabs.Select(tab => tab.IsSelected));
        Assert.True(viewModel.ShowMyChangeRequests);
        Assert.False(viewModel.ShowPipelines);
        Assert.True(GitLab.IsDisposed);
    }

    [Fact]
    public async Task SettingsPage_SignsInWithTheAccountThatIsChosen_AndLoadsTheProjects()
    {
        GitLab.Projects.AddRange([Core, new GitProject("2", "shop/shop-portal")]);
        var accounts = new Meerkat.App.Accounts.AccountRegistry(_settingsStore, _secrets);
        var account = accounts.Add("GitLab", "new-token").Account!;
        var source = new GitSettingsSource(_settingsStore, _secrets, accounts);
        var page = new GitSettingsPageViewModel(source, _factory);
        Assert.Same(accounts, page.Accounts);
        Assert.Null(page.AccountId);
        Assert.True(page.IsSignInOpen);

        // Choosing the account connects right away: whether its token works shows at once.
        page.AccountId = account.Id;
        await page.Connection;
        page.Projects[1].IsSelected = true;
        source.Update(page.ToSettings());

        Assert.Equal(GitConnectionState.Connected, page.ConnectionState);
        Assert.Equal("1 of 2", page.ProjectsCount);
        Assert.StartsWith("Connected as dev", page.ConnectionStatus);
        Assert.Equal(["shop/shop-core", "shop/shop-portal"], page.Projects.Select(option => option.Project.Name));
        Assert.Equal([new GitProject("2", "shop/shop-portal")], source.Current.Projects);
        Assert.True(page.HasStoredToken);
        Assert.Equal("new-token", _factory.Tokens[^1]);

        // The settings keep which account it is, and nothing of its token.
        Assert.Equal(account.Id, source.Current.AccountId);
        Assert.Equal("new-token", source.ReadToken(source.Current));
        Assert.DoesNotContain("new-token", System.Text.Json.JsonSerializer.Serialize(source.Current));
        Assert.False(_secrets.Secrets.ContainsKey("git/gitlab/gitlab.com"));

        // A token that is renewed on the page Accounts is the one the widget goes on with, and it is told so.
        var told = 0;
        source.Changed += (_, _) => told++;
        accounts.RenewToken(account.Id, "renewed-token");
        Assert.Equal(1, told);
        Assert.Equal("renewed-token", source.ReadToken(source.Current));
    }

    [Fact]
    public void SettingsPage_OffersWhatIsNoListAsOptions()
    {
        var source = new GitSettingsSource(_settingsStore, _secrets);
        var page = new GitSettingsPage(source, _factory);
        var told = 0;
        page.Changed += (_, _) => told++;
        var options = page.Options;

        Assert.Equal(("Which repositories show their runs, pull requests and reviews.", "Show"), (page.Description, page.OptionsTitle));
        Assert.Equal(["Only runs I triggered", "Interval", "Server URL"], options.Select(option => option.Title));
        Assert.Equal([false, true, true], options.Select(option => option.IsAdvanced));

        var mine = Assert.IsType<WidgetToggleOption>(options[0]);
        mine.Set(!mine.Get());
        Assert.Equal(mine.Get(), source.Current.OnlyMyBranches);

        // An interval is a number, and not one the widget would not keep to.
        var interval = Assert.IsType<WidgetTextOption>(options[1]);
        Assert.Equal(("60", "60"), (interval.Get(), interval.Default));
        Assert.Equal("Enter a number of seconds.", interval.Set("often"));
        Assert.Equal("At least 15 seconds.", interval.Set("5"));
        Assert.Equal(60, source.Current.IntervalSeconds);
        Assert.Null(interval.Set(" 90 "));
        Assert.Equal(90, source.Current.IntervalSeconds);

        // The server of the provider itself reads as nothing entered, so only a server of one's own counts as changed.
        var server = Assert.IsType<WidgetTextOption>(options[2]);
        Assert.Equal((string.Empty, string.Empty), (server.Get(), server.Default));
        Assert.Null(server.Set(" https://git.example.com "));
        Assert.Equal("https://git.example.com", source.Current.ServerUrl);
        Assert.Equal("https://git.example.com", server.Get());
        Assert.Null(server.Set(string.Empty));
        Assert.Equal(GitWidgetSettings.DefaultGitLabUrl, source.Current.ServerUrl);
        Assert.Equal(4, told);
    }

    [Fact]
    public void SettingsPage_AProjectIsAddedFromThoseOfferedAndRemovedAgain()
    {
        var page = new GitSettingsPageViewModel(new GitSettingsSource(_settingsStore, _secrets), _factory);
        var changes = 0;
        page.Changed += (_, _) => changes++;
        page.Projects.Add(new ProjectOptionViewModel(Core, isSelected: false));
        var core = page.Projects[0];
        Assert.True(core.IsOffered);

        // Without a token the form to enter one is open.
        Assert.True(page.IsSignInOpen);
        page.ToggleSignInCommand.Execute(null);
        Assert.False(page.IsSignInOpen);

        core.AddCommand.Execute(null);
        Assert.True(core.IsSelected);
        Assert.False(core.IsOffered);

        core.RemoveCommand.Execute(null);
        Assert.False(core.IsSelected);

        // Hidden by the search, it is not offered either.
        page.ProjectFilter = "nothing like it";
        Assert.False(core.IsOffered);
    }

    [Fact]
    public async Task SettingsPage_SwitchingTheProviderFollowsWithTheDefaultServer()
    {
        var page = new GitSettingsPageViewModel(new GitSettingsSource(_settingsStore, _secrets), _factory);
        page.Projects.Add(new ProjectOptionViewModel(Core, isSelected: true));

        page.IsGitHub = true;
        await page.TestConnectionCommand.ExecuteAsync(null);

        Assert.Equal(GitWidgetSettings.DefaultGitHubUrl, page.ServerUrl);
        Assert.Empty(page.Projects);
        Assert.Equal("Repositories", page.ProjectsLabel);
        Assert.Equal(GitConnectionState.Failed, page.ConnectionState);
        Assert.Equal("Choose an account first.", page.ConnectionStatus);
    }

    [Fact]
    public async Task SettingsPage_WithStoredTokenConnectsRightAwayAndOffersAllProjects()
    {
        var settings = new GitWidgetSettings { Projects = [Core] };
        _settingsStore.Save(GitWidget.WidgetId, settings);
        _secrets.Write(settings.SecretKey, "stored-token");
        GitLab.Projects.AddRange([Core, new GitProject("2", "shop/shop-portal"), new GitProject("3", "docs/handbook")]);

        var page = new GitSettingsPageViewModel(new GitSettingsSource(_settingsStore, _secrets), _factory);
        await page.Initialization;

        Assert.Equal(GitConnectionState.Connected, page.ConnectionState);
        Assert.Equal("Connected as dev", page.ConnectionStatus);
        Assert.True(page.HasStoredToken);
        Assert.Equal(["shop/shop-core", "shop/shop-portal", "docs/handbook"], page.Projects.Select(option => option.Project.Name));
        Assert.Equal([true, false, false], page.Projects.Select(option => option.IsSelected));
        Assert.Equal("1 of 3", page.ProjectsCount);

        Assert.Equal("stored-token", _factory.Tokens[^1]);

        page.ProjectFilter = "SHOP";
        Assert.Equal([true, true, false], page.Projects.Select(option => option.IsVisible));

        page.Projects[1].IsSelected = true;
        Assert.Equal("2 of 3", page.ProjectsCount);
    }

    [Fact]
    public async Task SettingsPage_RemovesTheStoredTokenAtOnceAndTellsTheWidget()
    {
        var settings = new GitWidgetSettings();
        _settingsStore.Save(GitWidget.WidgetId, settings);
        _secrets.Write(settings.SecretKey, "stored-token");
        var source = new GitSettingsSource(_settingsStore, _secrets);
        var viewModel = new GitSettingsPageViewModel(source, _factory);
        await viewModel.Initialization;
        var changes = 0;
        viewModel.Changed += (_, _) => changes++;

        viewModel.SignOutCommand.Execute(null);

        Assert.False(viewModel.HasStoredToken);
        Assert.Equal(GitConnectionState.NotConnected, viewModel.ConnectionState);
        Assert.Null(source.ReadToken(settings));
        Assert.Equal(1, changes);
    }

    [Theory]
    [InlineData(40, "40 s")]
    [InlineData(59.9, "59 s")]
    [InlineData(360, "6 min")]
    [InlineData(7200, "2 h")]
    [InlineData(259200, "3 d")]
    [InlineData(-5, "0 s")]
    public void RelativeTime_UsesOneRoundedDownUnit(double seconds, string expected)
    {
        Assert.Equal(expected, RelativeTime.Format(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public async Task APipelineTheProviderRefusesToRunAgain_IsReportedWithTheReason()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(new PipelineRun(Core, "21", "21", "main", null, PipelineStatus.Failed, now.AddMinutes(-2), now.AddMinutes(-3), "https://git.example.com/p/21"));
        GitLab.RetryFailure = new GitProviderException(GitFailureKind.Other, "403 Forbidden: the token may not run pipelines.");
        var viewModel = await LoadAsync();

        var result = await viewModel.Actions.Single(action => action.Id == "retry-failed-pipeline").Run(null, CancellationToken.None);

        Assert.Equal(WidgetActionResult.Failure("#21 could not be run again", "403 Forbidden: the token may not run pipelines."), result);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task APipelineThatIsGoneByTheTimeItIsChosen_IsNotActedOn()
    {
        var now = DateTimeOffset.Now;
        GitLab.Runs.Add(new PipelineRun(Core, "21", "21", "main", null, PipelineStatus.Failed, now.AddMinutes(-9), now.AddMinutes(-10), "https://git.example.com/p/21"));
        GitLab.Runs.Add(new PipelineRun(Core, "22", "22", "feature/import", null, PipelineStatus.Failed, now.AddMinutes(-2), now.AddMinutes(-3), "https://git.example.com/p/22"));
        var viewModel = await LoadAsync();
        var stale = new WidgetActionTarget("1/99", "hotfix", "#99", WidgetSeverity.Error);

        var retried = await viewModel.Actions.Single(action => action.Id == "retry-failed-pipeline").Run(stale, CancellationToken.None);
        var opened = await viewModel.Actions.Single(action => action.Id == "open-failed-log").Run(stale, CancellationToken.None);

        Assert.Equal(WidgetActionResult.Failure("hotfix is no longer there"), retried);
        Assert.Equal(WidgetActionResult.Failure("hotfix is no longer there"), opened);
        Assert.Empty(GitLab.Retried);
        Assert.Empty(_overlayCommands.OpenedUrls);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ASingleReviewRequest_IsOpenedWhereItIsReviewed()
    {
        GitLab.ReviewRequests.Add(new ChangeRequest("shop/shop-core", "!12", "Validate order numbers", "Robin", DateTimeOffset.Now.AddMinutes(-35), "https://git.example.com/mr/12"));
        var viewModel = await LoadAsync();
        var action = viewModel.Actions.Single(found => found.Id == "open-reviews");

        var result = await action.Run(null, CancellationToken.None);

        Assert.Equal("1 open", action.Hint);
        Assert.Same(WidgetActionResult.Done, result);
        Assert.Equal("https://git.example.com/mr/12", Assert.Single(_overlayCommands.OpenedUrls).ToString());
        Assert.Empty(_overlayCommands.ShownWidgets);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task SeveralReviewRequests_AreListedOnThePageForChoosing()
    {
        var now = DateTimeOffset.Now;
        GitLab.ReviewRequests.Add(new ChangeRequest("shop/shop-core", "!12", "Validate order numbers", "Robin", now.AddMinutes(-35), "https://git.example.com/mr/12"));
        GitLab.ReviewRequests.Add(new ChangeRequest("shop/shop-core", "!13", "Second", "Kim", now, "https://git.example.com/mr/13"));
        var viewModel = await LoadAsync();
        var action = viewModel.Actions.Single(found => found.Id == "open-reviews");

        var result = await action.Run(null, CancellationToken.None);

        // Opening both at once would be a guess; the panel shows them and the user picks.
        Assert.Equal("2 open", action.Hint);
        Assert.Same(WidgetActionResult.Done, result);
        Assert.Empty(_overlayCommands.OpenedUrls);
        Assert.Equal([GitWidget.WidgetId], _overlayCommands.ShownWidgets);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task WithNothingFailedAndNothingToReview_NoSuchActionIsOffered()
    {
        GitLab.Runs.Add(Run("31", "main", PipelineStatus.Success, DateTimeOffset.Now));
        var viewModel = await LoadAsync();

        Assert.DoesNotContain(viewModel.Actions, action => action.Id is "retry-failed-pipeline" or "open-failed-log" or "open-reviews");
        await viewModel.StopAsync();
    }

    // Left running: a widget that was stopped has let go of its provider and offers nothing that needs it.
    private async Task<GitWidgetViewModel> LoadAsync()
    {
        var viewModel = CreateViewModel(new GitWidgetSettings { Projects = [Core] }, token: "secret");
        viewModel.Start();
        await viewModel.RefreshAsync(CancellationToken.None);
        return viewModel;
    }

    private GitWidgetViewModel CreateViewModel(GitWidgetSettings settings, string? token)
    {
        _settingsStore.Save(GitWidget.WidgetId, settings);
        if (token is not null)
        {
            _secrets.Write(settings.SecretKey, token);
        }

        return new GitWidgetViewModel(
            _factory,
            new GitSettingsSource(_settingsStore, _secrets),
            _overlayState,
            _overlayCommands,
            TimeProvider.System);
    }

    private static PipelineSchedule Schedule(string id, string name, PipelineRun? lastRun, DateTimeOffset? nextRunAt) =>
        new(Core, id, name, "main", IsActive: true, nextRunAt, lastRun, "https://git.example.com/schedules");

    private static PipelineRun Run(string id, string branch, PipelineStatus status, DateTimeOffset time) =>
        new(Core, id, $"#{id}", branch, WorkflowName: null, status, time.AddSeconds(-1), time.AddSeconds(-1), $"https://git.example.com/p/{id}");
}

using System.IO;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Git.ViewModels;

namespace Meerkat.Tests.Git;

/// <summary>
/// What the Git widget shows of the actions plugins offer on its runs. The shell side is the real one,
/// so the switch that lets the widget share decides here as it does in Meerkat.
/// </summary>
public sealed class GitReportActionsTests : IAsyncLifetime
{
    private static readonly GitProject Core = new("1", "shop/shop-core");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeGitProviderFactory _factory = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly FakeOverlayCommands _commands = new();
    private readonly WidgetReports _reports;
    private readonly IMeerkatApp _plugin;
    private readonly GitWidgetViewModel _viewModel;
    private bool _isShared = true;

    public GitReportActionsTests()
    {
        var errorLog = new ErrorLog(Path.Combine(_directory, "error.log"));
        _reports = new WidgetReports(errorLog);
        var apps = new MeerkatApps(_reports, errorLog);
        _plugin = apps.For("Acme.Hints");

        var settings = new GitWidgetSettings { Projects = [Core] };
        _settingsStore.Save(GitWidget.WidgetId, settings);
        _secrets.Write(settings.SecretKey, "secret");
        var source = new GitSettingsSource(_settingsStore, _secrets);
        _viewModel = new GitWidgetViewModel(_factory, source, new FakeOverlayState(), _commands, TimeProvider.System, apps.For(MeerkatApps.BuiltIn));
        var widget = new GitWidget(_viewModel, new GitSettingsPage(source, _factory));
        _reports.Attach(() => [new RunningWidget(widget, _isShared)]);

        var now = DateTimeOffset.Now;
        GitLab.Runs.AddRange(
        [
            Run("11", "feature/import", PipelineStatus.Failed, now.AddMinutes(-6)),
            Run("12", "main", PipelineStatus.Success, now.AddMinutes(-4)),
        ]);
        GitLab.Schedules.Add(new PipelineSchedule(Core, "5", "Nightly build", "main", IsActive: true, now.AddHours(19), Run("31", "main", PipelineStatus.Failed, now.AddHours(-5)), "https://git.example.com/schedules"));
        GitLab.Schedules.Add(new PipelineSchedule(Core, "6", "Weekly report", "main", IsActive: true, now.AddDays(3), LastRun: null, "https://git.example.com/schedules"));
    }

    private FakeGitProvider GitLab => _factory.Providers[GitProviderKind.GitLab];

    private ReportActionsViewModel Failed => _viewModel.Pipelines.Single(row => row.IsFailed).ReportActions;

    public Task InitializeAsync()
    {
        _viewModel.Start();
        return _viewModel.RefreshAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await _viewModel.StopAsync();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void WithoutAPlugin_NoRowHasAButton()
    {
        Assert.All(_viewModel.Pipelines, row => Assert.Empty(row.ReportActions.Actions));
        Assert.All(_viewModel.Schedules, row => Assert.Empty(row.ReportActions.Actions));
    }

    [Fact]
    public void TheRunsThatFailed_ShowAButtonPerActionThatFitsThem()
    {
        Offer("why", "Why?", context => context.Report.Kind == GitWidgetViewModel.FailedPipelineKind);
        Offer("copy", "Copy log");
        Offer("never", "Never", _ => false);

        Assert.Equal("pipeline:1/11", Failed.ReportId);
        Assert.Equal(["Why?", "Copy log"], Failed.Actions.Select(action => action.ButtonText));
        Assert.Equal("From the plugin Acme.Hints", Failed.Actions[0].OwnerText);
        Assert.Empty(_viewModel.Pipelines.Single(row => !row.IsFailed).ReportActions.Actions);

        // The nightly build failed, the weekly report has not run yet.
        Assert.Equal([2, 0], _viewModel.Schedules.Select(row => row.ReportActions.Actions.Count));
        Assert.Null(_viewModel.Schedules[1].ReportActions.ReportId);
    }

    [Fact]
    public async Task WhileTheWidgetMayNotBeReadWithoutAsking_TheActionIsStillOfferedAndAnswers()
    {
        Offer("why", "Why?", run: context => WidgetActionResult.Success(context.Report.Id));

        _isShared = false;
        _reports.Refresh();
        Assert.Empty(Assert.Single(_reports.All()).Reports);
        Assert.Single(Failed.Actions);

        await Failed.Actions[0].RunCommand.ExecuteAsync(null);
        Assert.Equal("pipeline:1/11", Assert.Single(Failed.Results).Message);
    }

    [Fact]
    public async Task Run_ShowsWhatTheActionSaidBelowTheRun_UntilItIsPutAway()
    {
        WidgetReportContext? seen = null;
        Offer("why", "Why?", run: context =>
        {
            seen = context;
            return WidgetActionResult.Success("The queue was renamed.", "  12  queue 'imports' not found");
        });

        await Failed.Actions[0].RunCommand.ExecuteAsync(null);

        Assert.Equal((GitWidget.WidgetId, "pipeline:1/11", GitWidgetViewModel.FailedPipelineKind), (seen!.WidgetId, seen.Report.Id, seen.Report.Kind));
        var result = Assert.Single(Failed.Results);
        Assert.Equal(("Why? · Acme.Hints", "The queue was renamed.", true, false), (result.SourceText, result.Message, result.HasDetail, result.IsFailure));

        // The button stays, to ask again; the other run has nothing to show.
        Assert.Equal("Why?", Failed.Actions[0].ButtonText);
        Assert.False(_viewModel.Schedules[0].ReportActions.HasResults);

        // The rows are made anew by a refresh, the answer is still there.
        await _viewModel.RefreshAsync(CancellationToken.None);
        Assert.Equal("The queue was renamed.", Assert.Single(Failed.Results).Message);

        Failed.Results[0].DismissCommand.Execute(null);
        Assert.False(Failed.HasResults);
    }

    [Fact]
    public async Task Run_StaysBusyAcrossARefresh_AndTheAnswerReachesTheNewRow()
    {
        var working = new TaskCompletionSource<WidgetActionResult>();
        _plugin.Reports.Actions.Add(new Contribution<WidgetReportContext> { Id = "why", Label = "Why?", Run = (_, _) => working.Task });
        var asked = Failed;

        var running = asked.Actions[0].RunCommand.ExecuteAsync(null);
        Assert.Equal("Working …", Failed.Actions[0].ButtonText);
        Assert.False(Failed.Actions[0].IsIdle);

        // The rows are made anew while the plugin is at work.
        await _viewModel.RefreshAsync(CancellationToken.None);
        Assert.NotSame(asked, Failed);
        Assert.False(Failed.Actions[0].IsIdle);

        // The other run can be asked about meanwhile.
        Assert.True(_viewModel.Schedules[0].ReportActions.Actions[0].IsIdle);

        working.SetResult(WidgetActionResult.Success("The queue was renamed."));
        await running;

        Assert.Equal("The queue was renamed.", Assert.Single(Failed.Results).Message);
        Assert.True(Failed.Actions[0].IsIdle);
    }

    [Fact]
    public async Task AnActionThatFails_SaysWhyAndLeavesTheWidgetAlone()
    {
        _plugin.Reports.Actions.Add(new Contribution<WidgetReportContext> { Id = "why", Label = "Why?", Run = (_, _) => throw new InvalidOperationException("No model is set up.") });

        await Failed.Actions[0].RunCommand.ExecuteAsync(null);

        var result = Assert.Single(Failed.Results);
        Assert.Equal(("Why? failed", "No model is set up.", true), (result.Message, result.Detail, result.IsFailure));
        Assert.True(Failed.Actions[0].IsIdle);
        Assert.Null(_viewModel.ActionError);
    }

    [Fact]
    public async Task WhatWasSaid_GoesWhenThePipelineRunsAgainAndPasses()
    {
        Offer("why", "Why?");
        await Failed.Actions[0].RunCommand.ExecuteAsync(null);

        GitLab.Runs[0] = Run("11", "feature/import", PipelineStatus.Success, DateTimeOffset.Now);
        await _viewModel.RefreshAsync(CancellationToken.None);
        _reports.Refresh();

        Assert.All(_viewModel.Pipelines, row => Assert.False(row.ReportActions.HasResults));
        Assert.All(_viewModel.Pipelines, row => Assert.Empty(row.ReportActions.Actions));
    }

    [Fact]
    public async Task TheMenuOfARow_OpensItAndCopiesItsLink()
    {
        var copied = new List<string>();
        _viewModel.CopyText = text =>
        {
            copied.Add(text);
            return Task.CompletedTask;
        };
        var passed = _viewModel.Pipelines.Single(row => !row.IsFailed);

        _viewModel.OpenMenuCommand.Execute(passed);

        Assert.True(passed.Menu.IsOpen);
        var group = Assert.Single(passed.Menu.Groups);
        Assert.Equal((false, false), (group.HasTitle, group.HasLine));
        Assert.Equal(["Open in browser", "Copy link"], group.Items.Select(item => item.Title));

        await passed.Menu.ChooseCommand.ExecuteAsync(group.Items[0]);
        Assert.False(passed.Menu.IsOpen);
        Assert.Equal(new Uri("https://git.example.com/p/12"), Assert.Single(_commands.OpenedUrls));

        await passed.Menu.ChooseCommand.ExecuteAsync(group.Items[1]);
        Assert.Equal(["https://git.example.com/p/12"], copied);
        Assert.Null(_viewModel.ActionError);
    }

    [Fact]
    public async Task WithoutAClipboard_CopyingSaysSo()
    {
        var passed = _viewModel.Pipelines.Single(row => !row.IsFailed);

        await _viewModel.MenuFor(passed)[0].Items[^1].Run();
        Assert.Equal("The link could not be copied: the clipboard is not available.", _viewModel.ActionError);

        _viewModel.CopyText = _ => throw new InvalidOperationException("locked");
        await _viewModel.MenuFor(passed)[0].Items[^1].Run();
        Assert.Equal("The link could not be copied: locked", _viewModel.ActionError);
    }

    [Fact]
    public async Task TheMenuOfAFailedRun_ListsWhatEachPluginOffers_AndTheAnswerGoesBelowTheRun()
    {
        var working = new TaskCompletionSource<WidgetActionResult>();
        _plugin.Reports.Actions.Add(new Contribution<WidgetReportContext> { Id = "why", Label = "Why?", Run = (_, _) => working.Task });
        Offer("copy", "Copy log");
        var failed = _viewModel.Pipelines.Single(row => row.IsFailed);

        var groups = _viewModel.MenuFor(failed);

        Assert.Equal([null, null, "Acme.Hints"], groups.Select(group => group.Title));
        Assert.Equal(["Open in browser", "Open job log", "Copy link"], groups[0].Items.Select(item => item.Title));
        Assert.Equal(["Retry"], groups[1].Items.Select(item => item.Title));
        Assert.Equal((false, true), (groups[1].HasTitle, groups[1].HasLine));
        Assert.Equal(["Why?", "Copy log"], groups[2].Items.Select(item => item.Title));
        Assert.True(groups[2].HasLine);

        // Choosing closes the menu at once; that the plugin is at work is said with the row.
        _viewModel.OpenMenuCommand.Execute(failed);
        var chosen = failed.Menu.ChooseCommand.ExecuteAsync(failed.Menu.Groups[2].Items[0]);
        Assert.False(failed.Menu.IsOpen);
        Assert.Equal("Why? · Acme.Hints · working …", Assert.Single(Failed.Running).RunningText);
        Assert.Equal([false, true], _viewModel.MenuFor(failed)[2].Items.Select(item => item.IsEnabled));

        working.SetResult(WidgetActionResult.Success("The queue was renamed."));
        await chosen;

        Assert.Empty(Failed.Running);
        Assert.Equal("The queue was renamed.", Assert.Single(Failed.Results).Message);

        // Retrying is chosen in the menu as well.
        await _viewModel.MenuFor(failed)[1].Items[0].Run();
        Assert.Equal(["11"], GitLab.Retried);

        // The schedule whose last run failed has the same, a review request has nothing of a plugin.
        Assert.Equal([null, "Acme.Hints"], _viewModel.MenuFor(_viewModel.Schedules[0]).Select(group => group.Title));
    }

    private void Offer(string id, string label, Func<WidgetReportContext, bool>? appliesTo = null, Func<WidgetReportContext, WidgetActionResult>? run = null) =>
        _plugin.Reports.Actions.Add(new Contribution<WidgetReportContext>
        {
            Id = id,
            Label = label,
            AppliesTo = appliesTo,
            Run = (context, _) => Task.FromResult(run?.Invoke(context) ?? WidgetActionResult.Success("done")),
        });

    private static PipelineRun Run(string id, string branch, PipelineStatus status, DateTimeOffset time) =>
        new(Core, id, $"#{id}", branch, WorkflowName: null, status, time.AddSeconds(-1), time.AddSeconds(-1), $"https://git.example.com/p/{id}");
}

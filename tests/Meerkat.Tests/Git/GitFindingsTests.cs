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
/// What the Git widget shows of what other widgets found out about its runs. The shell side is the
/// real one, so the switch that lets the widget share decides here as it does in Meerkat.
/// </summary>
public sealed class GitFindingsTests : IAsyncLifetime
{
    private static readonly GitProject Core = new("1", "shop/shop-core");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeGitProviderFactory _factory = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly WidgetReports _reports;
    private readonly WidgetFindings _findings;
    private readonly GitWidgetViewModel _viewModel;
    private bool _isShared = true;

    public GitFindingsTests()
    {
        _reports = new WidgetReports(new ErrorLog(Path.Combine(_directory, "error.log")));
        _findings = new WidgetFindings(_reports);

        var settings = new GitWidgetSettings { Projects = [Core] };
        _settingsStore.Save(GitWidget.WidgetId, settings);
        _secrets.Write(settings.SecretKey, "secret");
        var source = new GitSettingsSource(_settingsStore, _secrets);
        _viewModel = new GitWidgetViewModel(_factory, source, new FakeOverlayState(), new FakeOverlayCommands(), TimeProvider.System, _findings);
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

    private ExplanationViewModel Failed => _viewModel.Pipelines.Single(row => row.IsFailed).Explanation;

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
    public void WithoutAnExplainer_NoRowOffersToAsk()
    {
        Assert.All(_viewModel.Pipelines, row => Assert.False(row.Explanation.CanAsk));
        Assert.All(_viewModel.Schedules, row => Assert.False(row.Explanation.CanAsk));
    }

    [Fact]
    public void WithAnExplainer_TheRunsThatFailedOfferToAskWithItsLabel()
    {
        Offer(Finding("…"));

        Assert.Equal("pipeline:1/11", Failed.ReportId);
        Assert.Equal("Why?", Failed.ButtonText);
        Assert.False(_viewModel.Pipelines.Single(row => !row.IsFailed).Explanation.CanAsk);

        // The nightly build failed, the weekly report has not run yet.
        Assert.Equal(["Why?", null], _viewModel.Schedules.Select(row => row.Explanation.Label));
        Assert.Null(_viewModel.Schedules[1].Explanation.ReportId);
    }

    [Fact]
    public void WhileTheWidgetMayNotShare_NobodyCanBeAsked()
    {
        Offer(Finding("…"));

        _isShared = false;
        _reports.Refresh();
        Assert.False(Failed.CanAsk);

        _isShared = true;
        _reports.Refresh();
        Assert.True(Failed.CanAsk);
    }

    [Fact]
    public async Task Explain_ShowsWhatWasFoundOnTheRowAndTakesTheButtonAway()
    {
        var finding = Finding("The queue was renamed.");
        Offer(finding);

        await _viewModel.ExplainCommand.ExecuteAsync(Failed);

        Assert.Same(finding, Failed.Finding);
        Assert.True(Failed.HasFinding);
        Assert.False(Failed.CanAsk);
        Assert.False(Failed.IsBusy);
        Assert.False(Failed.HasNote);
    }

    [Fact]
    public async Task Explain_StaysBusyAcrossARefresh_AndTheAnswerReachesTheNewRow()
    {
        var looking = new TaskCompletionSource<WidgetFinding?>();
        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => looking.Task));
        var asked = Failed;

        var explaining = _viewModel.ExplainCommand.ExecuteAsync(asked);
        Assert.Equal("Looking …", asked.ButtonText);
        Assert.False(asked.IsIdle);

        // The rows are made anew while the other widget is at work.
        await _viewModel.RefreshAsync(CancellationToken.None);
        Assert.NotSame(asked, Failed);
        Assert.True(Failed.IsBusy);

        // The other run can be asked about meanwhile.
        Assert.True(_viewModel.Schedules[0].Explanation.IsIdle);
        Assert.True(_viewModel.ExplainCommand.CanExecute(_viewModel.Schedules[0].Explanation));

        looking.SetResult(Finding("The queue was renamed."));
        await explaining;

        Assert.Equal("The queue was renamed.", Failed.Finding?.Text);
        Assert.False(Failed.IsBusy);
    }

    [Fact]
    public async Task Explain_ThatFindsNothing_SaysSo()
    {
        Offer(null);

        await _viewModel.ExplainCommand.ExecuteAsync(Failed);

        Assert.Equal("Nothing was found.", Failed.Note);
        Assert.Equal("Why?", Failed.ButtonText);

        // What was said stays through a refresh, and goes with the next attempt.
        await _viewModel.RefreshAsync(CancellationToken.None);
        Assert.Equal("Nothing was found.", Failed.Note);
    }

    [Fact]
    public async Task Explain_ThatFails_ShowsWhyAndLeavesTheWidgetAlone()
    {
        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => throw new InvalidOperationException("No model is set up.")));

        await _viewModel.ExplainCommand.ExecuteAsync(Failed);

        Assert.Equal("That did not work: No model is set up.", Failed.Note);
        Assert.True(Failed.CanAsk);
        Assert.True(Failed.IsIdle);
        Assert.Null(_viewModel.ActionError);
    }

    [Fact]
    public async Task AFindingAttachedWithoutBeingAskedFor_IsShown_AlsoAfterARefresh()
    {
        _findings.SetFinding(GitWidget.WidgetId, "pipeline:1/31", Finding("The runner was out of disk space."));

        Assert.Equal("The runner was out of disk space.", _viewModel.Schedules[0].Explanation.Finding?.Text);
        Assert.Null(Failed.Finding);

        await _viewModel.RefreshAsync(CancellationToken.None);
        Assert.Equal("The runner was out of disk space.", _viewModel.Schedules[0].Explanation.Finding?.Text);

        _findings.SetFinding(GitWidget.WidgetId, "pipeline:1/31", null);
        Assert.Null(_viewModel.Schedules[0].Explanation.Finding);
    }

    [Fact]
    public async Task AFinding_GoesWhenThePipelineRunsAgainAndPasses()
    {
        Offer(Finding("The queue was renamed."));
        await _viewModel.ExplainCommand.ExecuteAsync(Failed);

        GitLab.Runs[0] = Run("11", "feature/import", PipelineStatus.Success, DateTimeOffset.Now);
        await _viewModel.RefreshAsync(CancellationToken.None);
        _reports.Refresh();

        Assert.Null(_findings.FindingFor(GitWidget.WidgetId, "pipeline:1/11"));
        Assert.All(_viewModel.Pipelines, row => Assert.Null(row.Explanation.Finding));
    }

    private void Offer(WidgetFinding? answer) =>
        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => Task.FromResult(answer)));

    private static WidgetFinding Finding(string text) => new() { Title = "Probable cause", Text = text };

    private static PipelineRun Run(string id, string branch, PipelineStatus status, DateTimeOffset time) =>
        new(Core, id, $"#{id}", branch, WorkflowName: null, status, time.AddSeconds(-1), time.AddSeconds(-1), $"https://git.example.com/p/{id}");
}

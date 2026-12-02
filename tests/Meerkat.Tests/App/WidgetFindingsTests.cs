using System.IO;
using System.Windows;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

/// <summary>What one widget may attach to the reports of another, and who is asked to look into one.</summary>
public sealed class WidgetFindingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"));
    private readonly List<RunningWidget> _running = [];
    private readonly SharingWidget _git = new("git", "Git");
    private readonly WidgetReports _reports;
    private readonly WidgetFindings _findings;
    private int _changes;

    public WidgetFindingsTests()
    {
        _reports = new WidgetReports(new ErrorLog(Path.Combine(_directory, "error.log")));
        _reports.Attach(() => _running);
        _findings = new WidgetFindings(_reports);
        _findings.Changed += (_, _) => _changes++;
        _git.Offered.Add(Report("pipeline:1"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void SetFinding_AttachesToASharedReport_AndTellsSo()
    {
        Share(true);
        var finding = Finding("The queue was renamed.");

        _findings.SetFinding("git", "pipeline:1", finding);

        Assert.Same(finding, _findings.FindingFor("git", "pipeline:1"));
        Assert.Equal(1, _changes);

        _findings.SetFinding("git", "pipeline:1", null);

        Assert.Null(_findings.FindingFor("git", "pipeline:1"));
        Assert.Equal(2, _changes);

        // Taking away what is not there is nothing to tell.
        _findings.SetFinding("git", "pipeline:1", null);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void SetFinding_IsIgnoredForAReportThatIsNotSharedOrNotThere()
    {
        Share(false);
        _findings.SetFinding("git", "pipeline:1", Finding("…"));

        Share(true);
        _findings.SetFinding("git", "pipeline:2", Finding("…"));
        _findings.SetFinding("docker", "pipeline:1", Finding("…"));

        Assert.Null(_findings.FindingFor("git", "pipeline:1"));
        Assert.Null(_findings.FindingFor("git", "pipeline:2"));
        Assert.Null(_findings.FindingFor("docker", "pipeline:1"));
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void AFinding_GoesWithItsReport()
    {
        Share(true);
        _git.Offered.Add(Report("pipeline:2"));
        _findings.SetFinding("git", "pipeline:1", Finding("one"));
        _findings.SetFinding("git", "pipeline:2", Finding("two"));

        // Widgets report far more often than their reports change; the findings stay.
        _reports.Refresh();
        _reports.Refresh();
        Assert.NotNull(_findings.FindingFor("git", "pipeline:1"));

        _git.Offered.RemoveAt(0);
        _reports.Refresh();

        Assert.Null(_findings.FindingFor("git", "pipeline:1"));
        Assert.Equal("two", _findings.FindingFor("git", "pipeline:2")?.Text);
    }

    [Fact]
    public void AFinding_GoesWhenTheUserTakesThePermissionBack()
    {
        Share(true);
        _findings.SetFinding("git", "pipeline:1", Finding("one"));
        _reports.Refresh();
        _changes = 0;

        Share(false);
        _reports.Refresh();

        Assert.Null(_findings.FindingFor("git", "pipeline:1"));
        Assert.Equal(1, _changes);

        // Allowed again, the widget starts without it.
        Share(true);
        _reports.Refresh();
        Assert.Null(_findings.FindingFor("git", "pipeline:1"));
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void Offer_StandsUntilItIsWithdrawn_AndTheLastOneIsAsked()
    {
        Assert.Null(_findings.Explainer);

        var first = _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => Task.FromResult<WidgetFinding?>(null)));
        var second = _findings.Offer(new WidgetExplainer("Explain", (_, _, _) => Task.FromResult<WidgetFinding?>(null)));
        Assert.Equal("Explain", _findings.Explainer?.Label);
        Assert.Equal(2, _changes);

        second.Dispose();
        Assert.Equal("Why?", _findings.Explainer?.Label);

        first.Dispose();
        first.Dispose();
        Assert.Null(_findings.Explainer);
        Assert.Equal(4, _changes);
    }

    [Fact]
    public void CanExplain_NeedsAnExplainerAndASharedReport()
    {
        Share(true);
        Assert.False(_findings.CanExplain("git", "pipeline:1"));

        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => Task.FromResult<WidgetFinding?>(null)));
        Assert.True(_findings.CanExplain("git", "pipeline:1"));
        Assert.False(_findings.CanExplain("git", "pipeline:2"));

        Share(false);
        Assert.False(_findings.CanExplain("git", "pipeline:1"));
    }

    [Fact]
    public async Task ExplainAsync_HandsTheReportToTheExplainer_AndAttachesWhatItFound()
    {
        Share(true);
        _findings.Offer(new WidgetExplainer("Why?", async (source, report, cancellationToken) =>
            new WidgetFinding { Title = source.WidgetTitle, Text = await report.Read(cancellationToken) }));
        _changes = 0;

        var finding = await _findings.ExplainAsync("git", "pipeline:1", CancellationToken.None);

        Assert.Equal(("Git", "text of pipeline:1"), (finding?.Title, finding?.Text));
        Assert.Same(finding, _findings.FindingFor("git", "pipeline:1"));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task ExplainAsync_AsksNobodyAboutAReportThatIsNotShared()
    {
        Share(false);
        var asked = 0;
        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) =>
        {
            asked++;
            return Task.FromResult<WidgetFinding?>(Finding("…"));
        }));

        Assert.Null(await _findings.ExplainAsync("git", "pipeline:1", CancellationToken.None));
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task ExplainAsync_WithoutAnExplainerOrAFinding_ReturnsNull()
    {
        Share(true);
        Assert.Null(await _findings.ExplainAsync("git", "pipeline:1", CancellationToken.None));

        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => Task.FromResult<WidgetFinding?>(null)));
        Assert.Null(await _findings.ExplainAsync("git", "pipeline:1", CancellationToken.None));
        Assert.Null(_findings.FindingFor("git", "pipeline:1"));
    }

    [Fact]
    public async Task ExplainAsync_DropsWhatWasFoundAboutAReportThatIsGoneMeanwhile()
    {
        Share(true);
        var looking = new TaskCompletionSource<WidgetFinding?>();
        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => looking.Task));

        var explaining = _findings.ExplainAsync("git", "pipeline:1", CancellationToken.None);
        _git.Offered.Clear();
        looking.SetResult(Finding("too late"));
        await explaining;

        Assert.Null(_findings.FindingFor("git", "pipeline:1"));
    }

    [Fact]
    public async Task ExplainAsync_ThrowsWhatTheExplainerThrows_AndKeepsTheFindingThatWasThere()
    {
        Share(true);
        var before = Finding("before");
        _findings.SetFinding("git", "pipeline:1", before);
        _findings.Offer(new WidgetExplainer("Why?", (_, _, _) => throw new InvalidOperationException("No model is set up.")));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => _findings.ExplainAsync("git", "pipeline:1", CancellationToken.None));

        Assert.Equal("No model is set up.", exception.Message);
        Assert.Same(before, _findings.FindingFor("git", "pipeline:1"));
    }

    [Fact]
    public async Task AnAction_RunsWhatItWasGiven_AlsoThroughItsCommand()
    {
        var ran = 0;
        var action = new WidgetFindingAction
        {
            Label = "Dismiss",
            Run = () =>
            {
                ran++;
                return Task.CompletedTask;
            },
        };

        await action.Run();
        Assert.True(action.Command.CanExecute(null));
        action.Command.Execute(null);

        Assert.Equal(2, ran);
        Assert.Same(action.Command, action.Command);
    }

    private void Share(bool isShared)
    {
        _running.Clear();
        _running.Add(new RunningWidget(_git, isShared));
    }

    private static WidgetFinding Finding(string text) => new() { Title = "Probable cause", Text = text };

    private static WidgetReport Report(string id) => new()
    {
        Id = id,
        Title = id,
        Severity = WidgetSeverity.Error,
        Read = _ => Task.FromResult($"text of {id}"),
    };

    private sealed class SharingWidget(string id, string title) : IOverlayWidget
    {
        public string Id => id;

        public string Title => title;

        public FrameworkElement View => throw new NotSupportedException();

        public List<WidgetReport> Offered { get; } = [];

        public string ReportsDescription => "Failed pipelines.";

        public IReadOnlyList<WidgetReport> Reports => Offered;

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

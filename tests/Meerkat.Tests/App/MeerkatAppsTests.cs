using System.IO;
using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Notes;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

/// <summary>What plugins add to the reports of widgets, and what the widget that reports gets to show.</summary>
public sealed class MeerkatAppsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"));
    private readonly List<RunningWidget> _running = [];
    private readonly ReportingWidget _git = new("git", "Git");
    private readonly WidgetReports _reports;
    private readonly MeerkatApps _apps;
    private readonly IMeerkatApp _plugin;
    private readonly IMeerkatApp _widget;

    public MeerkatAppsTests()
    {
        var errorLog = new ErrorLog(Path.Combine(_directory, "error.log"));
        _reports = new WidgetReports(errorLog);
        _reports.Attach(() => _running);
        _apps = new MeerkatApps(_reports, errorLog);
        _plugin = _apps.For("Acme.Hints");
        _widget = _apps.For(MeerkatApps.BuiltIn);
        _git.Offered.Add(Report("pipeline:1", "pipeline-failed"));
        _running.Add(new RunningWidget(_git, IsShared: true));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void AnAction_IsOfferedForTheReportsItAppliesTo()
    {
        _git.Offered.Add(Report("branch:main", "branch-behind"));
        _plugin.Reports.Actions.Add(Action("why", "Why?", context => context.Report.Kind == "pipeline-failed"));
        _plugin.Reports.Actions.Add(Action("copy", "Copy"));

        var offered = _widget.Reports.ActionsFor("git", "pipeline:1");

        Assert.Equal(
            [("Acme.Hints/why", "Why?", "Acme.Hints"), ("Acme.Hints/copy", "Copy", "Acme.Hints")],
            offered.Select(action => (action.Id, action.Label, action.Owner)));
        Assert.All(offered, action => Assert.Null(action.Result));
        Assert.Equal(["Copy"], _widget.Reports.ActionsFor("git", "branch:main").Select(action => action.Label));
    }

    [Fact]
    public async Task WithoutTheSwitchOfTheUser_AnActionIsStillOfferedAndHandedItsReport_ButNothingIsReadWithoutAsking()
    {
        var asked = 0;
        _plugin.Reports.Actions.Add(Action("why", "Why?", run: _ =>
        {
            asked++;
            return WidgetActionResult.Success("because");
        }));
        var action = Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1"));

        // The switch is about what is read without asking; choosing an action on a report is the asking.
        _running[0] = new RunningWidget(_git, IsShared: false);

        Assert.Empty(Assert.Single(_widget.Reports.All()).Reports);
        Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1"));
        Assert.True((await action.Run(CancellationToken.None)).Succeeded);
        Assert.Equal(1, asked);

        // A report that is gone has no actions, and one that was shown before runs nothing.
        Assert.Empty(_widget.Reports.ActionsFor("git", "pipeline:gone"));
    }

    [Fact]
    public async Task Run_HandsTheReportToTheActionAndKeepsWhatItSaid()
    {
        WidgetReportContext? seen = null;
        _plugin.Reports.Actions.Add(Action("why", "Why?", run: context =>
        {
            seen = context;
            return WidgetActionResult.Success("The test stage ran out of memory", "  12  Killed");
        }));
        var changes = 0;
        _widget.Reports.Changed += (_, _) => changes++;

        var result = await Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1")).Run(CancellationToken.None);

        Assert.Equal(("git", "Git", "pipeline:1"), (seen!.WidgetId, seen.WidgetTitle, seen.Report.Id));
        Assert.Equal("The test stage ran out of memory", result.Message);
        Assert.True(changes > 0);

        // Asked again, as after a refresh of the widget: the answer is still there.
        var again = Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1"));
        Assert.Equal(result, again.Result);

        again.Dismiss();
        Assert.Null(Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1")).Result);
    }

    [Fact]
    public async Task WhileAnActionRuns_ItSaysSoAndIsNotStartedTwice()
    {
        var started = 0;
        var answer = new TaskCompletionSource<WidgetActionResult>();
        _plugin.Reports.Actions.Add(new Contribution<WidgetReportContext>
        {
            Id = "why",
            Label = "Why?",
            Run = (_, _) =>
            {
                started++;
                return answer.Task;
            },
        });

        var first = Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1")).Run(CancellationToken.None);
        var shown = Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1"));
        var second = shown.Run(CancellationToken.None);

        Assert.True(shown.IsRunning);
        Assert.Equal(1, started);

        answer.SetResult(WidgetActionResult.Success("because"));
        Assert.Equal("because", (await first).Message);
        Assert.Equal("because", (await second).Message);
        Assert.False(Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1")).IsRunning);
    }

    [Fact]
    public async Task AnActionThatThrows_FailsWithoutTakingAnythingAlong()
    {
        _plugin.Reports.Actions.Add(new Contribution<WidgetReportContext>
        {
            Id = "why",
            Label = "Why?",
            AppliesTo = _ => true,
            Run = (_, _) => throw new InvalidOperationException("no model"),
        });
        _plugin.Reports.Actions.Add(Action("broken", "Broken", _ => throw new InvalidOperationException("boom")));

        // The one that cannot say whether it applies is left out; the other is still offered.
        var action = Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1"));
        var result = await action.Run(CancellationToken.None);

        Assert.Equal((false, "Why? failed", "no model"), (result.Succeeded, result.Message, result.Detail));
        Assert.Contains("Action 'why' of 'Acme.Hints' failed", File.ReadAllText(Path.Combine(_directory, "error.log")));
    }

    [Fact]
    public async Task WhenTheReportIsGone_SoIsWhatWasSaidAboutIt()
    {
        _plugin.Reports.Actions.Add(Action("why", "Why?"));
        await Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1")).Run(CancellationToken.None);

        // The pipeline was fixed, and fails again later under the same id.
        _git.Offered.Clear();
        _reports.Refresh();
        _git.Offered.Add(Report("pipeline:1", "pipeline-failed"));
        _reports.Refresh();

        Assert.Null(Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1")).Result);
    }

    [Fact]
    public void AddingAnActionAgain_ReplacesIt_AndDisposingTakesItBack()
    {
        _plugin.Reports.Actions.Add(Action("why", "Why?"));
        var second = _plugin.Reports.Actions.Add(Action("why", "Explain"));

        // Another plugin may use the same id without getting in the way.
        _apps.For("Other").Reports.Actions.Add(Action("why", "Why not?"));

        Assert.Equal(["Explain", "Why not?"], _widget.Reports.ActionsFor("git", "pipeline:1").Select(action => action.Label));
        Assert.Equal(["\"Explain\" on reports"], _apps.Describe("Acme.Hints"));

        second.Dispose();

        Assert.Equal(["Why not?"], _widget.Reports.ActionsFor("git", "pipeline:1").Select(action => action.Label));
        Assert.Empty(_apps.Describe("Acme.Hints"));
    }

    [Fact]
    public void All_IsWhatTheSwitchLetsOut()
    {
        var source = Assert.Single(_plugin.Reports.All());

        Assert.Equal(("git", true, "pipeline-failed"), (source.WidgetId, source.IsShared, Assert.Single(source.Reports).Kind));
    }

    [Fact]
    public async Task TheMenuOfANote_TakesTheEntriesThatApply_AndAFailureStaysWithThePlugin()
    {
        var note = new NoteContext("Acme", "Work/Clients", @"C:\Notes\Work\Clients\Acme.md");
        NoteContext? seen = null;
        _plugin.Notes.NoteMenu.Add(new Contribution<NoteContext>
        {
            Id = "summarize",
            Label = "Summarize",
            AppliesTo = context => context.Folder.StartsWith("Work", StringComparison.Ordinal),
            Run = (context, _) =>
            {
                seen = context;
                return Task.FromResult(WidgetActionResult.Success("Summary added"));
            },
        });
        var broken = _plugin.Notes.NoteMenu.Add(new Contribution<NoteContext> { Id = "post", Label = "Post", Run = (_, _) => throw new InvalidOperationException("no server") });

        var entries = _widget.Notes.NoteMenuFor(note);

        Assert.Equal([("Acme.Hints/summarize", "Summarize", "Acme.Hints"), ("Acme.Hints/post", "Post", "Acme.Hints")], entries.Select(entry => (entry.Id, entry.Label, entry.Owner)));
        Assert.Equal("Summary added", (await entries[0].Run(CancellationToken.None)).Message);
        Assert.Same(note, seen);
        var failed = await entries[1].Run(CancellationToken.None);
        Assert.Equal((false, "Post failed", "no server"), (failed.Succeeded, failed.Message, failed.Detail));

        // Another note, another menu; and what was taken back is gone.
        Assert.Equal(["Post"], _widget.Notes.NoteMenuFor(note with { Folder = "Private" }).Select(entry => entry.Label));
        broken.Dispose();
        Assert.Equal(["\"Summarize\" in the menu of a note"], _apps.Describe("Acme.Hints"));
    }

    private static Contribution<WidgetReportContext> Action(
        string id,
        string label,
        Func<WidgetReportContext, bool>? appliesTo = null,
        Func<WidgetReportContext, WidgetActionResult>? run = null) => new()
        {
            Id = id,
            Label = label,
            AppliesTo = appliesTo,
            Run = (context, _) => Task.FromResult(run?.Invoke(context) ?? WidgetActionResult.Success("done")),
        };

    private static WidgetReport Report(string id, string kind) => new()
    {
        Id = id,
        Kind = kind,
        Title = id,
        Severity = WidgetSeverity.Error,
        Read = _ => Task.FromResult(id),
    };

    private sealed class ReportingWidget(string id, string title) : IOverlayWidget
    {
        public string Id => id;

        public string Title => title;

        public Control View => throw new NotSupportedException();

        public List<WidgetReport> Offered { get; } = [];

        public string? ReportsDescription => "Failed pipelines.";

        public IReadOnlyList<WidgetReport> Reports => Offered;

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

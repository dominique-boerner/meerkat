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
        _running.Add(new RunningWidget(_git));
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
    public async Task OnceTheWidgetIsSwitchedOff_NothingIsOfferedAndNothingRuns()
    {
        var asked = 0;
        _plugin.Reports.Actions.Add(Action("why", "Why?", run: _ =>
        {
            asked++;
            return WidgetActionResult.Success("because");
        }));
        var action = Assert.Single(_widget.Reports.ActionsFor("git", "pipeline:1"));

        // The user switches the widget off while the action is still shown.
        _running.Clear();

        Assert.Empty(_widget.Reports.ActionsFor("git", "pipeline:1"));
        Assert.False((await action.Run(CancellationToken.None)).Succeeded);
        Assert.Equal(0, asked);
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

        Assert.Equal(("git", "pipeline-failed"), (source.WidgetId, Assert.Single(source.Reports).Kind));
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

    [Fact]
    public void ANote_IsWrittenByWhoeverOfferedTo_AndByNobodyOtherwise()
    {
        Assert.False(_plugin.Notes.CanWrite);
        var refused = _plugin.Notes.AddQuickNote("the token expires on Friday");
        Assert.Equal((false, "The Notes widget is not running, so there is nowhere to write to."), (refused.Succeeded, refused.Error));

        var writer = new RecordingWriter();
        var offer = _widget.Notes.Provide(writer);

        Assert.True(_plugin.Notes.CanWrite);
        var quick = _plugin.Notes.AddQuickNote("  the token expires on Friday ");
        var created = _plugin.Notes.CreateNote(" Is it releasable? ", "Not yet.", "AI");
        Assert.Equal(["quick: the token expires on Friday", "note: AI/Is it releasable? = Not yet."], writer.Written);
        Assert.Equal("scratchpad", quick.Note?.Title);
        Assert.Equal(("Is it releasable?", "AI"), (created.Note?.Title, created.Note?.Folder));

        // Nothing to write is not handed on, and the top level is the folder nobody named.
        Assert.Equal("There is nothing to note.", _plugin.Notes.AddQuickNote("  ").Error);
        Assert.Equal("A note needs a title.", _plugin.Notes.CreateNote(" ", "text").Error);
        Assert.Equal(string.Empty, _plugin.Notes.CreateNote("Top", "text").Note?.Folder);
        Assert.Equal(3, writer.Written.Count);

        offer.Dispose();
        Assert.False(_plugin.Notes.CanWrite);
    }

    [Fact]
    public void ANoteThatCouldNotBeWritten_IsAFailureForThePlugin_AndTheLastOfferWrites()
    {
        var first = new RecordingWriter();
        var firstOffer = _widget.Notes.Provide(first);
        var second = new RecordingWriter { Fails = new IOException("The disk is full.") };
        _widget.Notes.Provide(second);

        var failed = _plugin.Notes.AddQuickNote("a thought");

        Assert.Equal((false, "The disk is full."), (failed.Succeeded, failed.Error));
        Assert.Empty(first.Written);
        Assert.Contains("Writing a quick note for 'Acme.Hints' failed", File.ReadAllText(Path.Combine(_directory, "error.log")), StringComparison.Ordinal);

        // The one who offered first takes back only its own offer.
        firstOffer.Dispose();
        Assert.True(_plugin.Notes.CanWrite);
    }

    [Fact]
    public void TheNotes_AreListedAndSearchedByWhoeverOfferedTo_AndThereAreNoneOtherwise()
    {
        Assert.False(_plugin.Notes.CanRead);
        Assert.Empty(_plugin.Notes.ListNotes());
        Assert.Empty(_plugin.Notes.SearchNotes("release"));

        var reader = new FixedReader();
        var offer = _widget.Notes.Provide(reader);

        Assert.True(_plugin.Notes.CanRead);
        Assert.Equal(["Release 2.10", "scratchpad"], _plugin.Notes.ListNotes().Select(note => note.Note.Title));
        var found = Assert.Single(_plugin.Notes.SearchNotes("  release "));
        Assert.Equal(("Release 2.10", "found: release"), (found.Note.Title, found.Snippet));

        // Nothing to search for is not handed on.
        Assert.Empty(_plugin.Notes.SearchNotes("  "));
        Assert.Equal(["release"], reader.Searched);

        offer.Dispose();
        Assert.False(_plugin.Notes.CanRead);
        Assert.Empty(_plugin.Notes.ListNotes());
    }

    [Fact]
    public void NotesThatCouldNotBeRead_AreNoneForThePlugin_AndTheLastOfferIsAsked()
    {
        var first = new FixedReader();
        var firstOffer = _widget.Notes.Provide(first);
        _widget.Notes.Provide(new FixedReader { Fails = new IOException("The folder is gone.") });

        Assert.Empty(_plugin.Notes.ListNotes());
        Assert.Empty(_plugin.Notes.SearchNotes("release"));

        Assert.Empty(first.Searched);
        var log = File.ReadAllText(Path.Combine(_directory, "error.log"));
        Assert.Contains("Listing the notes for 'Acme.Hints' failed", log, StringComparison.Ordinal);
        Assert.Contains("Searching the notes for 'Acme.Hints' failed", log, StringComparison.Ordinal);

        // The one who offered first takes back only its own offer.
        firstOffer.Dispose();
        Assert.True(_plugin.Notes.CanRead);
    }

    private sealed class FixedReader : INoteReader
    {
        private static readonly NoteContext Release = new("Release 2.10", "Plans", "Plans/Release 2.10.md");

        public List<string> Searched { get; } = [];

        public Exception? Fails { get; init; }

        public IReadOnlyList<NoteSummary> ListNotes() => Fails is null
            ? [new(Release, DateTimeOffset.UnixEpoch.AddDays(2)), new(new NoteContext("scratchpad", string.Empty, "scratchpad.md"), DateTimeOffset.UnixEpoch)]
            : throw Fails;

        public IReadOnlyList<NoteMatch> SearchNotes(string text)
        {
            if (Fails is not null)
            {
                throw Fails;
            }

            Searched.Add(text);
            return [new(Release, $"found: {text}")];
        }
    }

    private sealed class RecordingWriter : INoteWriter
    {
        public List<string> Written { get; } = [];

        public Exception? Fails { get; init; }

        public NoteWriteResult AddQuickNote(string text)
        {
            if (Fails is not null)
            {
                throw Fails;
            }

            Written.Add($"quick: {text}");
            return NoteWriteResult.Written(new NoteContext("scratchpad", string.Empty, "scratchpad.md"));
        }

        public NoteWriteResult CreateNote(string title, string markdown, string folder)
        {
            Written.Add($"note: {(folder.Length == 0 ? title : $"{folder}/{title}")} = {markdown}");
            return NoteWriteResult.Written(new NoteContext(title, folder, $"{title}.md"));
        }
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

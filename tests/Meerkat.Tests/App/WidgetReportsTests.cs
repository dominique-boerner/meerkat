using System.IO;
using System.Windows;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

/// <summary>What one widget may read of another, and when it is told that this changed.</summary>
public sealed class WidgetReportsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"));
    private readonly List<RunningWidget> _running = [];
    private readonly WidgetReports _reports;

    public WidgetReportsTests()
    {
        _reports = new WidgetReports(new ErrorLog(Path.Combine(_directory, "error.log")));
        _reports.Attach(() => _running);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void BeforeTheShellSaysWhatRuns_ThereIsNothingToRead()
    {
        var reports = new WidgetReports(new ErrorLog(Path.Combine(_directory, "error.log")));

        Assert.Empty(reports.All());
    }

    [Fact]
    public void All_HandsOutTheReportsOfAWidgetThatIsAllowedToShare()
    {
        var git = new SharingWidget("git", "Git") { Description = "Failed pipelines." };
        git.Offered.Add(Report("pipeline:1", WidgetSeverity.Error));
        _running.Add(new RunningWidget(git, IsShared: true));

        var source = Assert.Single(_reports.All());

        Assert.Equal(("git", "Git", "Failed pipelines.", true), (source.WidgetId, source.WidgetTitle, source.Description, source.IsShared));
        Assert.Equal(["pipeline:1"], source.Reports.Select(report => report.Id));
    }

    [Fact]
    public void All_NamesAWidgetThatIsNotAllowedToShare_ButDoesNotEvenAskIt()
    {
        var git = new SharingWidget("git", "Git") { Description = "Failed pipelines." };
        git.Offered.Add(Report("pipeline:1", WidgetSeverity.Error));
        _running.Add(new RunningWidget(git, IsShared: false));

        var source = Assert.Single(_reports.All());

        Assert.False(source.IsShared);
        Assert.Empty(source.Reports);
        Assert.Equal(0, git.TimesAsked);
    }

    [Fact]
    public void All_LeavesOutAWidgetThatSharesNothing_WhateverItLists()
    {
        var notes = new SharingWidget("notes", "Notes") { Description = null };
        notes.Offered.Add(Report("note:1", WidgetSeverity.Ok));
        _running.Add(new RunningWidget(notes, IsShared: true));

        Assert.Empty(_reports.All());
        Assert.Equal(0, notes.TimesAsked);
    }

    [Fact]
    public void All_GoesOnWithTheOthersWhenAWidgetFails()
    {
        _running.Add(new RunningWidget(new SharingWidget("broken", "Broken") { Description = "Things.", Failure = new InvalidOperationException("boom") }, IsShared: true));
        _running.Add(new RunningWidget(new SharingWidget("git", "Git") { Description = "Failed pipelines." }, IsShared: true));

        Assert.Equal(["git"], _reports.All().Select(source => source.WidgetId));
        Assert.Contains("Widget 'broken' failed to list its reports", File.ReadAllText(Path.Combine(_directory, "error.log")));
    }

    [Fact]
    public void Refresh_TellsOnlyWhenSomethingElseIsOffered()
    {
        var git = new SharingWidget("git", "Git") { Description = "Failed pipelines." };
        _running.Add(new RunningWidget(git, IsShared: true));
        var changes = 0;
        _reports.Changed += (_, _) => changes++;

        // A widget is there to be read.
        _reports.Refresh();
        Assert.Equal(1, changes);

        // Widgets report far more often than their reports change.
        _reports.Refresh();
        _reports.Refresh();
        Assert.Equal(1, changes);

        // A new report.
        git.Offered.Add(Report("pipeline:1", WidgetSeverity.Error));
        _reports.Refresh();
        Assert.Equal(2, changes);

        // The same report says something else.
        git.Offered[0] = Report("pipeline:1", WidgetSeverity.Ok);
        _reports.Refresh();
        Assert.Equal(3, changes);

        // The user takes the permission back.
        _running[0] = new RunningWidget(git, IsShared: false);
        _reports.Refresh();
        Assert.Equal(4, changes);

        // The widget is switched off.
        _running.Clear();
        _reports.Refresh();
        Assert.Equal(5, changes);
    }

    private static WidgetReport Report(string id, WidgetSeverity severity) => new()
    {
        Id = id,
        Kind = "pipeline-failed",
        Title = id,
        Severity = severity,
        Read = _ => Task.FromResult(id),
    };

    private sealed class SharingWidget(string id, string title) : IOverlayWidget
    {
        public string Id => id;

        public string Title => title;

        public FrameworkElement View => throw new NotSupportedException();

        public string? Description { get; init; }

        public Exception? Failure { get; init; }

        public List<WidgetReport> Offered { get; } = [];

        public int TimesAsked { get; private set; }

        public string? ReportsDescription => Failure is null ? Description : throw Failure;

        public IReadOnlyList<WidgetReport> Reports
        {
            get
            {
                TimesAsked++;
                return Offered;
            }
        }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

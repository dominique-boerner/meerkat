using System.IO;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Notes;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Tests.Notes;

/// <summary>What plugins add to the menu of a note, as the Notes widget offers and runs it. The shell side is the real one.</summary>
public sealed class NotesMenuTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"));
    private readonly InMemoryNoteStore _store = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly ManualTimeProvider _time = new(new DateTime(2026, 11, 27, 15, 42, 0));
    private readonly IMeerkatApp _plugin;
    private readonly NotesWidgetViewModel _viewModel;

    public NotesMenuTests()
    {
        var errorLog = new ErrorLog(Path.Combine(_directory, "error.log"));
        var apps = new MeerkatApps(new WidgetReports(errorLog), errorLog);
        _plugin = apps.For("Acme.Summaries");
        _store.Write("Ideas", "at the top");
        _store.Write("Work/Clients/Acme", "notes on Acme");
        _viewModel = new NotesWidgetViewModel(_store, new NotesSettingsSource(_settingsStore), _time, commands: null, apps.For(MeerkatApps.BuiltIn));
        _viewModel.Start();
        _viewModel.Open("Work/Clients/Acme");
    }

    public void Dispose()
    {
        _viewModel.Stop();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private NoteListItemViewModel Row(string name) => _viewModel.Notes.Single(item => item.Name == name);

    [Fact]
    public void APlugin_AddsAQuickNoteToTheScratchpad_AsItIs()
    {
        Assert.True(_plugin.Notes.CanWrite);

        var written = _plugin.Notes.AddQuickNote("- the test token expires\non Friday");

        Assert.Equal(("Scratchpad", string.Empty), (written.Note?.Title, written.Note?.Folder));
        var scratchpad = _store.Read(NotesWidgetViewModel.ScratchpadName);

        // With the time, on one line, and as a note although it begins like a task.
        Assert.Contains("- 15:42 - the test token expires on Friday", scratchpad, StringComparison.Ordinal);
        Assert.DoesNotContain("- [ ]", scratchpad, StringComparison.Ordinal);

        // The page stays on the note that was open.
        Assert.Equal("Acme", _viewModel.Title);
    }

    [Fact]
    public void APlugin_CreatesANote_ThatNeverReplacesOne()
    {
        var first = _plugin.Notes.CreateNote("Is it releasable?", "Not yet.\r\nTwo runs failed.", " AI / Answers ");
        var second = _plugin.Notes.CreateNote("Is it releasable?", "Yes.", "AI/Answers");

        // What a file cannot be named with is left out; the second one gets a title of its own.
        var title = OperatingSystem.IsWindows() ? "Is it releasable" : "Is it releasable?";
        Assert.Equal((title, "AI/Answers"), (first.Note?.Title, first.Note?.Folder));
        Assert.Equal($"{title} 2", second.Note?.Title);
        Assert.Equal("Not yet.\nTwo runs failed.", _store.Read($"AI/Answers/{title}"));
        Assert.Equal("Yes.", _store.Read($"AI/Answers/{title} 2"));

        // It is in the list, and the page stays on the note that was open.
        Assert.Contains(_viewModel.Notes, item => item.Name == "AI");
        Assert.Equal("Acme", _viewModel.Title);
    }

    [Fact]
    public void APlugin_ListsTheNotesOfAllFolders_WithoutTheArchive()
    {
        _store.Write(NotesWidgetViewModel.ScratchpadName, "## Tasks\n- [ ] renew the token");
        _store.Write(NotesWidgetViewModel.ArchiveName, "- [x] done long ago");

        Assert.True(_plugin.Notes.CanRead);
        var notes = _plugin.Notes.ListNotes();

        Assert.Equal(
            [("Acme", "Work/Clients"), ("Ideas", string.Empty), ("Scratchpad", string.Empty)],
            notes.Select(listed => (listed.Note.Title, listed.Note.Folder)).Order());
        Assert.All(notes, listed => Assert.Equal(_store.GetFilePath(listed.Note.Folder.Length == 0 && listed.Note.Title == "Scratchpad"
            ? NotesWidgetViewModel.ScratchpadName
            : listed.Note.Folder.Length == 0 ? listed.Note.Title : $"{listed.Note.Folder}/{listed.Note.Title}"), listed.Note.FilePath));
    }

    [Fact]
    public void APlugin_SearchesTheNotes_AsThePageDoes()
    {
        _store.Write(NotesWidgetViewModel.ArchiveName, "notes on Acme, put away");

        var found = Assert.Single(_plugin.Notes.SearchNotes("ACME"));

        Assert.Equal(("Acme", "Work/Clients", "notes on Acme"), (found.Note.Title, found.Note.Folder, found.Snippet));
        Assert.Empty(_plugin.Notes.SearchNotes("nowhere to be found"));
    }

    [Fact]
    public void AStoppedWidget_ListsNothing()
    {
        _viewModel.Stop();

        Assert.False(_plugin.Notes.CanRead);
        Assert.Empty(_plugin.Notes.ListNotes());
        Assert.Empty(_plugin.Notes.SearchNotes("Acme"));
    }

    [Fact]
    public void APlugin_IsToldWhyANoteWasNotWritten()
    {
        // The names Meerkat writes to itself are taken, even where no such note is there yet.
        Assert.Equal("archive 2", _plugin.Notes.CreateNote("archive", "text").Note?.Title);

        Assert.Equal("\"/ . /\" has nothing in it that a file can be named with.", _plugin.Notes.CreateNote("/ . /", "text").Error);
        Assert.Equal("\"../Elsewhere\" cannot be used as a folder.", _plugin.Notes.CreateNote("Plan", "text", "../Elsewhere").Error);

        _store.FailWrites = true;
        Assert.Equal("The disk is full.", _plugin.Notes.CreateNote("Plan", "text").Error);
        Assert.Equal("The disk is full.", _plugin.Notes.AddQuickNote("a thought").Error);
    }

    [Fact]
    public void AStoppedWidget_WritesForNobody()
    {
        _viewModel.Stop();

        Assert.False(_plugin.Notes.CanWrite);
        Assert.False(_plugin.Notes.AddQuickNote("a thought").Succeeded);
    }

    [Fact]
    public void WithoutAPlugin_TheMenuHasNothingAdded() =>
        Assert.All(_viewModel.Notes, item => Assert.Empty(_viewModel.GetMenuEntries(item)));

    [Fact]
    public void AnEntry_IsOfferedForNotesButNotForFolders_AndIsToldWhichNote()
    {
        var asked = new List<NoteContext>();
        _plugin.Notes.NoteMenu.Add(new Contribution<NoteContext>
        {
            Id = "summarize",
            Label = "Summarize",
            AppliesTo = note =>
            {
                asked.Add(note);
                return true;
            },
            Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
        });

        var entry = Assert.Single(_viewModel.GetMenuEntries(Row("Work/Clients/Acme")));

        Assert.Equal(("Summarize", "Acme.Summaries"), (entry.Label, entry.Owner));
        Assert.Equal(new NoteContext("Acme", "Work/Clients", @"C:\Notes\Work\Clients\Acme.md"), Assert.Single(asked));
        Assert.Empty(_viewModel.GetMenuEntries(Row("Work")));

        // The scratchpad is a note as well, at the top level and under the title it shows.
        Assert.Single(_viewModel.GetMenuEntries(Row(NotesWidgetViewModel.ScratchpadName)));
        Assert.Equal(("Scratchpad", string.Empty), (asked[^1].Title, asked[^1].Folder));
    }

    [Fact]
    public async Task Run_SaysWhatThePluginAnswered_AndShowsWhatItChanged()
    {
        _plugin.Notes.NoteMenu.Add(new Contribution<NoteContext>
        {
            Id = "summarize",
            Label = "Summarize",
            Run = (note, _) =>
            {
                // As a plugin would do through the file.
                _store.Write("Work/Clients/Acme", "Summary: a client.\n\nnotes on Acme");
                return Task.FromResult(WidgetActionResult.Success("Summary added"));
            },
        });

        await _viewModel.RunMenuEntryAsync(Assert.Single(_viewModel.GetMenuEntries(Row("Work/Clients/Acme"))));

        Assert.Equal(("Summary added", false), (_viewModel.SaveState, _viewModel.HasError));
        Assert.Contains("Summary: a client.", _store.Read("Work/Clients/Acme"));
    }

    [Fact]
    public async Task AnEntryThatFails_SaysWhyAndLeavesTheNoteAlone()
    {
        _plugin.Notes.NoteMenu.Add(new Contribution<NoteContext> { Id = "summarize", Label = "Summarize", Run = (_, _) => throw new InvalidOperationException("No model is set up.") });

        await _viewModel.RunMenuEntryAsync(Assert.Single(_viewModel.GetMenuEntries(Row("Ideas"))));

        Assert.Equal(("Summarize failed: No model is set up.", true), (_viewModel.SaveState, _viewModel.HasError));
        Assert.Equal("at the top", _store.Read("Ideas")?.Trim());
        Assert.Equal("Acme", _viewModel.Title);
    }
}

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

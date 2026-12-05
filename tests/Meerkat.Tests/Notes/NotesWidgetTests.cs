using Meerkat.Abstractions;
using Meerkat.Platform.Remote;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Tests.Notes;

/// <summary>What the Notes widget offers the shell: its hotkeys and its actions in the action search.</summary>
public sealed class NotesWidgetTests
{
    private const string Scratchpad = NotesWidgetViewModel.ScratchpadName;

    private readonly InMemoryNoteStore _store = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly ManualTimeProvider _time = new(new DateTime(2026, 11, 27, 15, 42, 0));
    private readonly FakeOverlayCommands _commands = new();
    private readonly NotesWidgetViewModel _viewModel;
    private readonly NotesWidget _widget;

    public NotesWidgetTests()
    {
        var settings = new NotesSettingsSource(_settingsStore);
        _viewModel = new NotesWidgetViewModel(_store, settings, _time, _commands);
        _widget = new NotesWidget(_viewModel, new NotesSettingsPage(settings), _commands);
    }

    [Fact]
    public void TheWidget_OffersAHotkeyForEachWayOfCapturing()
    {
        // Their ids are what a changed combination is stored under, so they must not change.
        Assert.Equal(
            [("quick-note", "Quick note", "Ctrl+Alt+N"), ("new-task", "New task", "Ctrl+Alt+T")],
            _widget.Hotkeys.Select(hotkey => (hotkey.Id, hotkey.Title, hotkey.DefaultGesture)));
        Assert.Equal(("notes", "Notes"), (_widget.Id, _widget.Title));
        Assert.NotNull(_widget.SettingsPage);
    }

    [Fact]
    public void TheCommandsForCapturing_NameHotkeysOfThisWidget() =>
        Assert.Equal(
            _widget.Hotkeys.Select(hotkey => $"{_widget.Id}/{hotkey.Id}"),
            RemoteCommands.All.Select(info => info.WidgetHotkey).OfType<string>());

    [Fact]
    public async Task TextThatMatchedNoAction_IsKeptAsAQuickNote()
    {
        await _widget.StartAsync(CancellationToken.None);
        var action = Find("quick-note");

        var result = await action.RunWithText!("Test token expires on Friday", CancellationToken.None);

        Assert.Equal("Save as quick note", action.TextTitle);
        Assert.Equal((true, "Saved to the quick notes"), (result.Succeeded, result.Message));
        Assert.EndsWith("- 15:42 Test token expires on Friday\n", _store.Read(Scratchpad));
    }

    [Fact]
    public async Task AQuickNoteThatCannotBeWritten_IsReportedAsFailed()
    {
        await _widget.StartAsync(CancellationToken.None);
        _store.FailWrites = true;

        var result = await Find("quick-note").RunWithText!("Do not lose this", CancellationToken.None);

        // The search closes with the result, so it must not claim the thought was kept.
        Assert.Equal((false, "The note could not be saved"), (result.Succeeded, result.Message));
        Assert.Null(_store.Read(Scratchpad));
    }

    [Fact]
    public async Task NewNote_CreatesOneAndOpensThePanelOnIt()
    {
        _store.Write("Untitled", "taken");
        await _widget.StartAsync(CancellationToken.None);

        var result = await Find("new-note").Run(null, CancellationToken.None);

        Assert.Same(WidgetActionResult.Done, result);
        Assert.Equal(string.Empty, _store.Read("Untitled 2"));
        Assert.Equal("Untitled 2", _viewModel.Notes.Single(note => note.IsSelected).Name);
        Assert.Equal(["notes"], _commands.ShownWidgets);
    }

    [Fact]
    public async Task OpenNote_ListsTheNotesAndFindsThemByTheirText()
    {
        _store.Now = new DateTime(2026, 11, 20, 9, 0, 0);
        _store.Write("Keycloak setup", "export the realm");
        _store.Write("Ideas", "nothing relevant");
        await _widget.StartAsync(CancellationToken.None);
        var action = Find("open-note");

        var listed = Assert.Single(action.Targets!());
        Assert.Equal("Notes", listed.Title);
        Assert.Equal(Scratchpad, listed.Targets[0].Id);
        Assert.Equal(["Ideas", "Keycloak setup"], listed.Targets.Skip(1).Select(target => target.Id).Order());
        Assert.Equal("20 Nov", listed.Targets.Single(target => target.Id == "Ideas").Hint);

        // A note is as often remembered by something in it as by its title; the place it was found in is shown.
        var found = Assert.Single(action.FindTargets!("REALM"));
        Assert.Equal("Found in the text", found.Title);
        Assert.Equal(("Keycloak setup", "Keycloak setup", "export the realm"), (found.Targets[0].Id, found.Targets[0].Title, found.Targets[0].Hint));
        Assert.Empty(Assert.Single(action.FindTargets("   ")).Targets);
    }

    [Fact]
    public async Task OpenNote_OpensItWhateverThePageIsNarrowedDownTo()
    {
        _store.Write("Keycloak setup", "export the realm");
        _store.Write("Ideas", "nothing relevant");
        await _widget.StartAsync(CancellationToken.None);
        var action = Find("open-note");
        var target = action.Targets!()[0].Targets.Single(note => note.Id == "Keycloak setup");
        _viewModel.SearchText = "ideas";

        var result = await action.Run(target, CancellationToken.None);

        Assert.Same(WidgetActionResult.Done, result);
        Assert.Equal(@"Notes\Keycloak setup.md", _viewModel.PathText);
        Assert.Equal(["notes"], _commands.ShownWidgets);
    }

    [Fact]
    public async Task ANoteThatIsGoneByTheTimeItIsChosen_IsNotOpened()
    {
        _store.Write("Ideas", "nothing relevant");
        await _widget.StartAsync(CancellationToken.None);
        var action = Find("open-note");
        var target = action.Targets!()[0].Targets.Single(note => note.Id == "Ideas");
        _store.Delete("Ideas");

        var gone = await action.Run(target, CancellationToken.None);
        var withoutTarget = await action.Run(null, CancellationToken.None);

        Assert.Equal((false, "Ideas is no longer there"), (gone.Succeeded, gone.Message));
        Assert.Equal((false, "The note is no longer there"), (withoutTarget.Succeeded, withoutTarget.Message));
        Assert.Empty(_commands.ShownWidgets);
    }

    [Fact]
    public async Task TheStatusCard_FollowsTheTasksOfTheScratchpad()
    {
        var changes = 0;
        EventHandler onChanged = (_, _) => changes++;
        _widget.StatusChanged += onChanged;
        await _widget.StartAsync(CancellationToken.None);
        await Find("quick-note").RunWithText!("[] Review !1287", CancellationToken.None);

        // Only tasks the user pinned are shown next to the status bar.
        Assert.Null(_widget.StatusCard);
        _viewModel.TogglePinCommand.Execute(null);

        Assert.Equal("Tasks · 0 of 1 done", _widget.StatusCard?.Title);
        Assert.Equal(1, changes);

        // Whoever stopped listening is not told any more.
        _widget.StatusChanged -= onChanged;
        var before = changes;
        await Find("quick-note").RunWithText!("[] Check mapping", CancellationToken.None);
        Assert.Equal(before, changes);
        await _widget.StopAsync(CancellationToken.None);
    }

    private WidgetAction Find(string id) => _widget.Actions.Single(action => action.Id == id);
}

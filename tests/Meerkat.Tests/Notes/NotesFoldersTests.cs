using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Tests.Notes;

/// <summary>Notes sorted into folders: how the list shows them, and how notes and folders are moved, named and removed.</summary>
public class NotesFoldersTests
{
    private const string Scratchpad = NotesWidgetViewModel.ScratchpadName;

    // The question names where deleted things go, which differs from system to system.
    private static readonly string Bin = OperatingSystem.IsWindows() ? "the Windows recycle bin" : "the trash";

    private readonly InMemoryNoteStore _store = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly ManualTimeProvider _time = new(new DateTime(2026, 11, 27, 15, 42, 0));

    [Fact]
    public void Folders_AreClosedUntilTheyAreClicked()
    {
        _store.Now = new DateTime(2026, 11, 20, 9, 0, 0);
        _store.Write("Ideas", "at the top");
        _store.Write("Work/Sprint review", "notes");
        _store.Write("Work/Clients/Acme", "notes");
        _store.CreateFolder("Archive 2025");
        var viewModel = Start();

        // Folders come first, by name, and say how many notes are in them at any depth.
        Assert.Equal(
            [
                new NoteListItemViewModel(Scratchpad, "Scratchpad", "empty", IsScratchpad: true, IsSelected: true),
                new NoteListItemViewModel("Archive 2025", "Archive 2025", "0", IsScratchpad: false, IsSelected: false, IsFolder: true),
                new NoteListItemViewModel("Work", "Work", "2", IsScratchpad: false, IsSelected: false, IsFolder: true),
                new NoteListItemViewModel("Ideas", "Ideas", "20 Nov", IsScratchpad: false, IsSelected: false),
            ],
            viewModel.Notes);
        Assert.Equal("scratchpad and 3 notes", viewModel.Summary);

        Toggle(viewModel, "Work");
        Toggle(viewModel, "Work/Clients");

        Assert.Equal(
            [(Scratchpad, 0), ("Archive 2025", 0), ("Work", 0), ("Work/Clients", 1), ("Work/Clients/Acme", 2), ("Work/Sprint review", 1), ("Ideas", 0)],
            viewModel.Notes.Select(item => (item.Name, item.Depth)));
        Assert.Equal(["Acme", "Sprint review"], viewModel.Notes.Where(item => item.Depth > 0 && !item.IsFolder).Select(item => item.Title));
        Assert.True(viewModel.Notes.Single(item => item.Name == "Work").IsExpanded);

        // Which folders are open is kept, so the list looks the same after a restart.
        Assert.Equal(["Work", "Work/Clients"], _settingsStore.Load<NotesWidgetSettings>("notes").ExpandedFolders);
        Assert.Equal(7, Start().Notes.Count);

        Toggle(viewModel, "Work");
        Assert.Equal(4, viewModel.Notes.Count);
    }

    [Fact]
    public void CollapseAll_ClosesEveryFolderAndKeepsTheNoteOpen()
    {
        _store.Write("Work/Clients/Acme", "notes");
        _store.Write("Recipes/Bread", "flour");
        var viewModel = Start();
        viewModel.Open("Work/Clients/Acme");
        Toggle(viewModel, "Recipes");
        Assert.Equal(6, viewModel.Notes.Count);

        viewModel.CollapseAllCommand.Execute(null);

        Assert.Equal([Scratchpad, "Recipes", "Work"], viewModel.Notes.Select(item => item.Name));
        Assert.Empty(_settingsStore.Load<NotesWidgetSettings>("notes").ExpandedFolders);

        // The note stays open, and the folder it is in says so while it is closed.
        Assert.Equal("Acme", viewModel.Title);
        Assert.True(viewModel.Notes.Single(item => item.Name == "Work").IsSelected);
    }

    [Fact]
    public void ANoteInAFolder_ShowsItsTitleAndItsPath()
    {
        _store.Write("Work/Sprint review", "notes");
        var viewModel = Start();
        Toggle(viewModel, "Work");

        viewModel.SelectCommand.Execute(viewModel.Notes.Single(item => item.Name == "Work/Sprint review"));

        Assert.Equal("Sprint review", viewModel.Title);
        Assert.Equal(@"Notes\Work/Sprint review.md", viewModel.PathText);
        Assert.Equal("Work", viewModel.FolderText);

        // Closed, the folder stands in for the open note it holds.
        Toggle(viewModel, "Work");
        Assert.True(viewModel.Notes.Single(item => item.Name == "Work").IsSelected);

        // Renaming keeps the note in its folder.
        Assert.True(viewModel.Rename("Retro"));
        Assert.NotNull(_store.Read("Work/Retro"));
        Assert.Null(_store.Read("Retro"));
    }

    [Fact]
    public void NotesOfTheSameTitle_CanLiveInDifferentFolders()
    {
        _store.Write("scratchpad", "## Tasks\n");
        _store.Write("Work/scratchpad", "an ordinary note");
        _store.Write("Work/archive", "another one");
        var viewModel = Start();
        Toggle(viewModel, "Work");

        // Only at the top level those two names belong to Meerkat.
        Assert.Equal(["Work/archive", "Work/scratchpad"], viewModel.Notes.Where(item => item.Depth == 1).Select(item => item.Name).Order());
        Assert.Equal("scratchpad and 2 notes", viewModel.Summary);
    }

    [Fact]
    public void NewNoteInAFolder_OpensTheFolderAndTheNote()
    {
        _store.Write("Work/Untitled", "taken");
        var viewModel = Start();
        var titleEdits = 0;
        viewModel.TitleEditRequested += (_, _) => titleEdits++;

        viewModel.NewNoteIn("Work");

        Assert.Equal(string.Empty, _store.Read("Work/Untitled 2"));
        Assert.Equal("Untitled 2", viewModel.Title);
        Assert.Equal(1, titleEdits);
        Assert.Contains(viewModel.Notes, item => item is { Name: "Work/Untitled 2", IsSelected: true, Depth: 1 });

        // The button below the list keeps adding at the top level.
        viewModel.NewNoteCommand.Execute(null);
        Assert.Equal(string.Empty, _store.Read("Untitled"));
    }

    [Fact]
    public void NewFolder_IsNamedRightAway()
    {
        _store.CreateFolder("New folder");
        var viewModel = Start();

        viewModel.NewFolderCommand.Execute(null);

        Assert.True(viewModel.Notes.Single(item => item.Name == "New folder 2").IsRenaming);
        Assert.True(viewModel.RenameFolder("New folder 2", " Work "));
        Assert.Equal(["New folder", "Work"], _store.ListFolders().Order());
        Assert.DoesNotContain(viewModel.Notes, item => item.IsRenaming);

        // In a folder, the new one is listed there, so that folder is opened.
        viewModel.NewFolderIn("Work");
        Assert.Contains(viewModel.Notes, item => item is { Name: "Work/New folder", Depth: 1, IsRenaming: true });

        // Left without a name of its own, the folder keeps the one it got.
        Assert.True(viewModel.RenameFolder("Work/New folder", null));
        Assert.Contains("Work/New folder", _store.ListFolders());
        Assert.False(viewModel.HasError);
    }

    [Theory]
    [InlineData("Taken")]
    [InlineData("a/b")]
    [InlineData("..")]
    public void RenameFolder_RefusesNamesThatCannotBeUsed(string name)
    {
        _store.CreateFolder("Work");
        _store.CreateFolder("Taken");
        var viewModel = Start();
        viewModel.BeginRenameFolder("Work");

        Assert.False(viewModel.RenameFolder("Work", name));

        Assert.True(viewModel.HasError);
        Assert.Equal(["Taken", "Work"], _store.ListFolders().Order());
    }

    [Fact]
    public void RenamingAFolder_KeepsTheNoteOpenAndTheFoldersInItListed()
    {
        _store.Write("Work/Clients/Acme", "notes");
        var viewModel = Start();
        Assert.True(viewModel.Open("Work/Clients/Acme"));
        viewModel.BeginRenameFolder("Work");

        Assert.True(viewModel.RenameFolder("Work", "Job"));

        Assert.Equal(@"Notes\Job/Clients/Acme.md", viewModel.PathText);
        Assert.Equal("Job › Clients", viewModel.FolderText);
        Assert.Contains(viewModel.Notes, item => item is { Name: "Job/Clients/Acme", IsSelected: true, Depth: 2 });
        Assert.Equal(["Job", "Job/Clients"], _settingsStore.Load<NotesWidgetSettings>("notes").ExpandedFolders);

        // Ending the typing a second time, as the view does when the field goes away, changes nothing.
        Assert.True(viewModel.RenameFolder("Work", "Elsewhere"));
        Assert.Equal(["Job", "Job/Clients"], _store.ListFolders().Order());
    }

    [Fact]
    public void Move_PutsANoteIntoAFolderAndBackToTheTopLevel()
    {
        _store.Write("Ideas", "text");
        _store.Write("Work/Ideas", "another text");
        _store.CreateFolder("Private");
        var viewModel = Start();
        Assert.True(viewModel.Open("Ideas"));

        Assert.True(viewModel.Move("Ideas", isFolder: false, "Private"));

        Assert.Equal("text", _store.Read("Private/Ideas"));
        Assert.Equal(@"Notes\Private/Ideas.md", viewModel.PathText);
        Assert.Contains(viewModel.Notes, item => item is { Name: "Private/Ideas", IsSelected: true, Depth: 1 });

        // Where a note of that title is already, it cannot go.
        Assert.False(viewModel.Move("Private/Ideas", isFolder: false, "Work"));
        Assert.True(viewModel.HasError);
        Assert.Equal("another text", _store.Read("Work/Ideas"));

        Assert.True(viewModel.Move("Private/Ideas", isFolder: false, NotePath.Root));
        Assert.Equal("text", _store.Read("Ideas"));
        Assert.Equal(string.Empty, viewModel.FolderText);
        Assert.False(viewModel.HasError);

        // The scratchpad stays at the top level, and nothing else may take its name there.
        Assert.False(viewModel.Move(Scratchpad, isFolder: false, "Work"));
        _store.Write("Work/archive", "an ordinary note");
        Assert.False(viewModel.Move("Work/archive", isFolder: false, NotePath.Root));
        Assert.NotNull(_store.Read("Work/archive"));
    }

    [Fact]
    public void Move_PutsAFolderIntoAnotherButNotIntoItself()
    {
        _store.Write("Work/Clients/Acme", "notes");
        _store.CreateFolder("Private");
        var viewModel = Start();
        Assert.True(viewModel.Open("Work/Clients/Acme"));

        Assert.False(viewModel.Move("Work", isFolder: true, "Work/Clients"));
        Assert.True(viewModel.HasError);

        Assert.True(viewModel.Move("Work/Clients", isFolder: true, "Private"));

        Assert.Equal("notes", _store.Read("Private/Clients/Acme"));
        Assert.Equal(@"Notes\Private/Clients/Acme.md", viewModel.PathText);
        Assert.Contains(viewModel.Notes, item => item is { Name: "Private/Clients/Acme", IsSelected: true });
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public void MoveTargets_AreTheFoldersARowCanGoTo()
    {
        _store.Write("Ideas", "text");
        _store.Write("Work/Clients/Acme", "notes");
        _store.CreateFolder("Private");
        var viewModel = Start();
        Toggle(viewModel, "Work");

        Assert.Equal(["Private", "Work", "Work/Clients"], Targets("Ideas"));

        // A folder neither goes where it is, nor into itself or what it holds.
        Assert.Equal(["Private"], Targets("Work"));
        Assert.Equal([NotePath.Root, "Private"], Targets("Work/Clients"));
        Assert.Equal(("Top level", "Work › Clients"), (viewModel.GetMoveTargets(viewModel.Notes.Single(item => item.Name == "Work/Clients"))[0].Title, viewModel.GetMoveTargets(viewModel.Notes.Single(item => item.Name == "Ideas"))[2].Title));
        Assert.Empty(Targets(Scratchpad));

        string[] Targets(string name) => [.. viewModel.GetMoveTargets(viewModel.Notes.Single(item => item.Name == name)).Select(target => target.Folder)];
    }

    [Fact]
    public void DeleteFolder_TakesItsNotesAlongAndReturnsToTheScratchpad()
    {
        _store.Write("Ideas", "text");
        _store.Write("Work/Clients/Acme", "notes");
        var viewModel = Start();
        Assert.True(viewModel.Open("Work/Clients/Acme"));

        viewModel.DeleteFolder("Work");

        Assert.Null(_store.Read("Work/Clients/Acme"));
        Assert.Empty(_store.ListFolders());
        Assert.True(viewModel.IsScratchpad);
        Assert.Equal([Scratchpad, "Ideas"], viewModel.Notes.Select(item => item.Name));
        Assert.Empty(_settingsStore.Load<NotesWidgetSettings>("notes").ExpandedFolders);
    }

    [Fact]
    public void AFolderThatIsNotEmpty_IsDeletedOnlyAfterTheUserConfirmedIt()
    {
        _store.Write("Work/Sprint review", "notes");
        _store.Write("Work/Clients/Acme", "notes");
        _store.Write("Private/Diary", "notes");
        _store.CreateFolder("Empty");
        var viewModel = Start();

        viewModel.RequestDeleteFolder("Work");

        Assert.True(viewModel.HasPendingDeletion);
        Assert.Equal(new FolderDeletion("Work", "Work", $"1 subfolder and 2 notes go to {Bin}."), viewModel.PendingDeletion);
        Assert.NotNull(_store.Read("Work/Sprint review"));

        viewModel.CancelDeletionCommand.Execute(null);
        Assert.False(viewModel.HasPendingDeletion);
        Assert.NotNull(_store.Read("Work/Sprint review"));

        viewModel.RequestDeleteFolder("Private");
        Assert.Equal($"1 note goes to {Bin}.", viewModel.PendingDeletion?.Text);
        viewModel.ConfirmDeletionCommand.Execute(null);
        Assert.False(viewModel.HasPendingDeletion);
        Assert.Null(_store.Read("Private/Diary"));

        // Nothing is lost with an empty folder, so there is nothing to ask.
        viewModel.RequestDeleteFolder("Empty");
        Assert.False(viewModel.HasPendingDeletion);
        Assert.Equal(["Work", "Work/Clients"], _store.ListFolders().Order());
    }

    [Fact]
    public void ANoteNamedLikeAFolder_IsNotTakenForWhatIsInIt()
    {
        _store.Write("Work", "a note at the top level");
        _store.Write("Work/Sprint review", "notes");
        var viewModel = Start();
        Assert.True(viewModel.Open("Work"));

        viewModel.RequestDeleteFolder("Work");
        Assert.Equal($"1 note goes to {Bin}.", viewModel.PendingDeletion?.Text);
        viewModel.ConfirmDeletionCommand.Execute(null);

        Assert.Equal("a note at the top level", _store.Read("Work"));
        Assert.Equal("Work", viewModel.Title);
        Assert.False(viewModel.IsScratchpad);
    }

    [Fact]
    public void Delete_RemovesANoteThatIsNotOpenAndLeavesTheOpenOneAlone()
    {
        _store.Write("Ideas", "text");
        _store.Write("Work/Sprint review", "notes");
        var viewModel = Start();
        Assert.True(viewModel.Open("Ideas"));

        viewModel.Delete("Work/Sprint review");

        Assert.Null(_store.Read("Work/Sprint review"));
        Assert.Equal("Ideas", viewModel.Title);

        viewModel.Delete("Ideas");
        Assert.True(viewModel.IsScratchpad);

        viewModel.Capture("Note", Meerkat.Widgets.Notes.Scratchpad.CaptureKind.QuickNote);
        viewModel.Delete(Scratchpad);
        Assert.NotNull(_store.Read(Scratchpad));
    }

    [Fact]
    public void AFolder_CanBeOpenedWithoutAClickAndShownInTheFileManager()
    {
        _store.Write("Work/Clients/Acme", "notes");
        var viewModel = Start();

        // As when something is held over a closed folder while it is dragged.
        viewModel.ExpandFolder("Work");
        viewModel.ExpandFolder("Work");
        Assert.Equal([Scratchpad, "Work", "Work/Clients"], viewModel.Notes.Select(item => item.Name));

        viewModel.OpenFolderExternally("Work/Clients");
        Assert.Equal("Work/Clients", _store.OpenedFolder);
        viewModel.OpenFolderCommand.Execute(null);
        Assert.Equal(NotePath.Root, _store.OpenedFolder);
    }

    [Fact]
    public void ASearch_ListsWhatItFoundWithoutTheFoldersAndSaysWhereItIs()
    {
        _store.Now = new DateTime(2026, 11, 20, 9, 0, 0);
        _store.Write("Work/Clients/Acme", "export the realm");
        _store.Write("Ideas", "nothing relevant");
        var viewModel = Start();

        viewModel.SearchText = "realm";

        // The folder is closed, yet the note in it is found.
        Assert.Equal(
            new NoteListItemViewModel("Work/Clients/Acme", "Acme", "20 Nov", IsScratchpad: false, IsSelected: false, "export the realm", Location: "Work › Clients"),
            viewModel.Notes[1]);
        Assert.Equal(2, viewModel.Notes.Count);

        // The name of a folder finds the notes in it.
        viewModel.SearchText = "clients";
        Assert.Equal([Scratchpad, "Work/Clients/Acme"], viewModel.Notes.Select(item => item.Name));

        // Opening a note by its name, as the action search does, opens the folders it is in.
        viewModel.SearchText = string.Empty;
        Assert.True(viewModel.Open("Work/Clients/Acme"));
        Assert.Contains(viewModel.Notes, item => item is { Name: "Work/Clients/Acme", IsSelected: true, Depth: 2 });
        Assert.Equal(("Work/Clients/Acme", "Acme"), (viewModel.Search("REALM")[0].Name, viewModel.Search("REALM")[0].Title));
        Assert.Equal([Scratchpad, "Work/Clients/Acme", "Ideas"], viewModel.ListAll().Select(item => item.Name).OrderBy(name => name == "Ideas"));
    }

    [Fact]
    public void ChangingTheSettings_KeepsTheFoldersOpen()
    {
        _store.Write("Work/Sprint review", "notes");
        var settings = new NotesSettingsSource(_settingsStore);
        var viewModel = new NotesWidgetViewModel(_store, settings, _time);
        viewModel.Start();
        var page = new NotesSettingsPageViewModel(settings.Current);
        Toggle(viewModel, "Work");

        // The page was opened before the folder was; it must not put back what it knew then.
        page.PinTasks = true;
        settings.Update(page.ToSettings(settings.Current));

        Assert.Equal(["Work"], settings.Current.ExpandedFolders);
        Assert.Contains(viewModel.Notes, item => item.Name == "Work/Sprint review");
    }

    [Fact]
    public void TheWidthOfTheList_IsKeptWithinItsLimits()
    {
        var settings = new NotesSettingsSource(_settingsStore);
        var viewModel = new NotesWidgetViewModel(_store, settings, _time);
        viewModel.Start();
        Assert.Equal(NotesWidgetViewModel.DefaultListWidth, viewModel.ListWidth);

        viewModel.SaveListWidth(263.6);
        Assert.Equal(264, _settingsStore.Load<NotesWidgetSettings>("notes").ListWidth);
        Assert.Equal(264, viewModel.ListWidth);

        // The settings page leaves it alone, as it does not show it.
        settings.Update(new NotesSettingsPageViewModel(new NotesWidgetSettings()).ToSettings(settings.Current));
        Assert.Equal(264, viewModel.ListWidth);

        viewModel.SaveListWidth(5000);
        Assert.Equal(NotesWidgetViewModel.MaxListWidth, viewModel.ListWidth);

        viewModel.SaveListWidth(null);
        Assert.Null(_settingsStore.Load<NotesWidgetSettings>("notes").ListWidth);
        Assert.Equal(NotesWidgetViewModel.DefaultListWidth, viewModel.ListWidth);
    }

    [Theory]
    [InlineData("Work/Ideas", "Work", "Ideas", 1)]
    [InlineData("Ideas", "", "Ideas", 0)]
    [InlineData("a/b/c", "a/b", "c", 2)]
    public void NotePath_SplitsAPathIntoFolderAndTitle(string path, string folder, string leaf, int depth)
    {
        Assert.Equal((folder, leaf, depth), (NotePath.Folder(path), NotePath.Leaf(path), NotePath.Depth(path)));
        Assert.Equal(path, NotePath.Combine(folder, leaf));
    }

    [Fact]
    public void NotePath_TellsWhatIsWithinAFolderAndWhatCanBeAName()
    {
        Assert.True(NotePath.IsWithin("Work/Ideas", "Work"));
        Assert.Equal(OperatingSystem.IsWindows(), NotePath.IsWithin("work", "Work"));
        Assert.True(NotePath.IsWithin("Ideas", NotePath.Root));
        Assert.False(NotePath.IsWithin("Workshop/Ideas", "Work"));
        Assert.Equal("Job/Clients/Acme", NotePath.Rebase("Work/Clients/Acme", "Work", "Job"));

        Assert.True(NotePath.IsValid("Work/Sprint review"));
        Assert.All(["", "Work/", "/Work", "Work//Ideas", "../Ideas", "Work/.git", "Work/Ideas.", " Work"], path => Assert.False(NotePath.IsValid(path), path));

        // What another system could not hold is a name all the same where such a file can exist.
        Assert.All(["a:b", @"a\b"], path => Assert.Equal(!OperatingSystem.IsWindows(), NotePath.IsValid(path)));
    }

    private static void Toggle(NotesWidgetViewModel viewModel, string folder) =>
        viewModel.SelectCommand.Execute(viewModel.Notes.Single(item => item.Name == folder));

    private NotesWidgetViewModel Start()
    {
        var viewModel = new NotesWidgetViewModel(_store, new NotesSettingsSource(_settingsStore), _time);
        viewModel.Start();
        return viewModel;
    }
}

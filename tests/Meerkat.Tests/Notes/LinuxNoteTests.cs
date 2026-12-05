using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Tests.Notes;

/// <summary>
/// What the notes do where the file system tells letter case apart and where there is no recycle bin of
/// Windows: names another system could not hold are refused, and what is deleted goes to the trash of the
/// desktop.
/// </summary>
public sealed class LinuxNoteTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("meerkat-notes-").FullName;
    private readonly FileNoteStore _store;

    public LinuxNoteTests()
    {
        var settings = new InMemoryWidgetSettingsStore();
        settings.Save("notes", new NotesWidgetSettings { Directory = InDirectory("Notes") });
        _store = new FileNoteStore(new NotesSettingsSource(settings)) { Trash = new FreedesktopTrash(InDirectory("Trash")) };
    }

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [OnLinuxTheory]
    [InlineData("a:b")]
    [InlineData("what?")]
    [InlineData("a*b")]
    [InlineData("<a>")]
    [InlineData("a|b")]
    [InlineData("say \"x\"")]
    [InlineData("tab\there")]
    [InlineData("ends with dot.")]
    [InlineData("ends with space ")]
    [InlineData("CON")]
    [InlineData("nul.old")]
    [InlineData("Com1")]
    [InlineData("LPT9 .txt")]
    public void NamesWindowsCannotHave_AreRefused(string name)
    {
        _store.Write("Ideas", "text");

        Assert.False(_store.Rename("Ideas", name));
        Assert.Equal(["Ideas"], _store.List().Select(note => note.Name));
    }

    [Theory]
    [InlineData("Console")]
    [InlineData("COM10")]
    [InlineData("Grüße – 2026 (neu)")]
    public void OtherNames_AreAllowed(string name) => Assert.True(PortableFileNames.IsAllowedOnWindows(name, ".md"));

    [OnLinuxFact]
    public void AName_TooLongForTheFileSystem_IsRefusedAndNotThrown()
    {
        _store.Write("Ideas", "text");

        // Fewer than 255 characters, but more than 255 bytes.
        Assert.False(_store.Rename("Ideas", new string('ü', 140)));
    }

    [OnLinuxFact]
    public void Names_ThatDifferOnlyInCase_DoNotExistSideBySide()
    {
        _store.Write("Ideas", "text");
        _store.Write("Other", "text");

        Assert.False(_store.Rename("Other", "IDEAS"));
        Assert.True(_store.Rename("Ideas", "ideas"));
        Assert.Equal(["Other", "ideas"], _store.List().Select(note => note.Name).Order(StringComparer.Ordinal));
    }

    [OnLinuxFact]
    public void ADeletedNote_GoesToTheTrashAndCanBeRestored()
    {
        _store.Write("Grüße 1", "first");
        _store.Delete("Grüße 1");
        _store.Write("Grüße 1", "second");
        _store.Delete("Grüße 1");

        Assert.Empty(_store.List());
        Assert.Equal("first", File.ReadAllText(InDirectory("Trash/files/Grüße 1.md")));
        Assert.Equal("second", File.ReadAllText(InDirectory("Trash/files/Grüße 1.2.md")));

        var record = File.ReadAllLines(InDirectory("Trash/info/Grüße 1.md.trashinfo"));
        Assert.Equal("[Trash Info]", record[0]);
        Assert.Equal($"Path={_directory}/Notes/Gr%C3%BC%C3%9Fe%201.md", record[1]);
        Assert.Matches(@"^DeletionDate=\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$", record[2]);
    }

    [OnLinuxFact]
    public void AFileThatCannotBeMoved_LeavesNoRecordInTheTrash()
    {
        var trash = new FreedesktopTrash(InDirectory("Trash"));

        Assert.Throws<FileNotFoundException>(() => trash.Move(InDirectory("gone.md")));

        Assert.Empty(Directory.EnumerateFileSystemEntries(InDirectory("Trash/info")));
    }

    [OnLinuxTheory]
    [InlineData("a:b")]
    [InlineData("what?")]
    [InlineData("CON")]
    [InlineData("ends with space ")]
    public void FolderNamesWindowsCannotHave_AreRefused(string name)
    {
        _store.CreateFolder("Work");

        Assert.False(_store.CreateFolder(name));
        Assert.False(_store.CreateFolder($"Work/{name}"));
        Assert.False(_store.RenameFolder("Work", name));
        Assert.False(_store.Rename("Ideas", $"{name}/Ideas"));
        Assert.Equal(["Work"], _store.ListFolders());
    }

    [OnLinuxFact]
    public void WhatIsNamedSoAlready_CanStillBeMovedAround()
    {
        Directory.CreateDirectory(InDirectory("Notes/a:b"));
        Directory.CreateDirectory(InDirectory("Notes/Archive of 2025"));
        _store.Write("what?", "text");

        Assert.True(_store.Rename("what?", "a:b/what?"));
        Assert.True(_store.RenameFolder("a:b", "Archive of 2025/a:b"));
        Assert.Equal(["Archive of 2025/a:b/what?"], _store.List().Select(note => note.Name));
    }

    [OnLinuxFact]
    public void Folders_ThatDifferOnlyInCase_AreNotCreated()
    {
        Assert.True(_store.CreateFolder("Work"));
        Assert.True(_store.CreateFolder("Private"));

        Assert.False(_store.CreateFolder("work"));
        Assert.False(_store.RenameFolder("Private", "WORK"));

        // Its own name in other letters is a rename like any other.
        Assert.True(_store.RenameFolder("Work", "work"));
        Assert.Equal(["Private", "work"], _store.ListFolders().Order(StringComparer.Ordinal));
    }

    [OnLinuxFact]
    public void FoldersOfAnotherProgram_ThatDifferOnlyInCase_AreListedApart()
    {
        // Written past the checks and past the store, as a synchronization may do. The store must not watch the folder
        // yet: it would report these files from another thread, some time later. The widget hands that on to the
        // thread it was started on, which a test does not have, so it would list the notes again while they are looked at.
        Directory.CreateDirectory(InDirectory("Notes/Work"));
        Directory.CreateDirectory(InDirectory("Notes/work"));
        File.WriteAllText(InDirectory("Notes/Work/Upper.md"), "text");
        File.WriteAllText(InDirectory("Notes/work/Lower.md"), "text");
        var settings = new InMemoryWidgetSettingsStore();
        var model = new NotesWidgetViewModel(_store, new NotesSettingsSource(settings), new ManualTimeProvider(new DateTime(2026, 11, 27, 15, 42, 0)));
        model.Start();

        model.SelectCommand.Execute(model.Notes.Single(item => item.Name == "work"));

        Assert.Equal(["Lower"], model.Notes.Where(item => item.Depth == 1).Select(item => item.Title));
        model.RequestDeleteFolder("work");
        Assert.Equal("1 note goes to the trash.", model.PendingDeletion?.Text);
        model.Stop();
    }

    [OnLinuxFact]
    public void ADeletedFolder_GoesToTheTrashWithAllThatIsInIt()
    {
        _store.Write("Work/Clients/Acme", "notes");
        File.WriteAllText(InDirectory("Notes/Work/.hidden"), "of another program");

        _store.DeleteFolder("Work");

        Assert.Empty(_store.ListFolders());
        Assert.True(File.Exists(InDirectory("Trash/files/Work/Clients/Acme.md")));
        Assert.True(File.Exists(InDirectory("Trash/files/Work/.hidden")));
        Assert.Equal($"Path={_directory}/Notes/Work", File.ReadAllLines(InDirectory("Trash/info/Work.trashinfo"))[1]);
    }

    // What a folder from another file system takes, where renaming it into the trash is not possible.
    [OnLinuxFact]
    public void AFolderThatIsCopied_ArrivesWholeAndKeepsItsLinks()
    {
        Directory.CreateDirectory(InDirectory("outside"));
        File.WriteAllText(InDirectory("outside/kept"), "kept");
        Directory.CreateDirectory(InDirectory("folder/nested"));
        File.WriteAllText(InDirectory("folder/nested/.hidden"), "hidden");
        Directory.CreateSymbolicLink(InDirectory("folder/link"), InDirectory("outside"));

        FreedesktopTrash.CopyThenRemove(InDirectory("folder"), InDirectory("copy"));

        Assert.False(Directory.Exists(InDirectory("folder")));
        Assert.Equal("hidden", File.ReadAllText(InDirectory("copy/nested/.hidden")));
        Assert.Equal(InDirectory("outside"), new DirectoryInfo(InDirectory("copy/link")).LinkTarget);
        Assert.Equal("kept", File.ReadAllText(InDirectory("outside/kept")));
    }

    [OnLinuxFact]
    public void AFolderThatCannotBeCopiedWhole_StaysWhereItIs()
    {
        // Whoever may read everything cannot be kept from it.
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        Directory.CreateDirectory(InDirectory("folder/closed"));
        File.WriteAllText(InDirectory("folder/open"), "open");
        File.SetUnixFileMode(InDirectory("folder/closed"), UnixFileMode.None);
        try
        {
            Assert.ThrowsAny<Exception>(() => FreedesktopTrash.CopyThenRemove(InDirectory("folder"), InDirectory("copy")));

            Assert.True(File.Exists(InDirectory("folder/open")));
            Assert.False(Directory.Exists(InDirectory("copy")));
        }
        finally
        {
            File.SetUnixFileMode(InDirectory("folder/closed"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [OnLinuxTheory]
    [InlineData("~", "")]
    [InlineData("~/Notes", "/Notes")]
    [InlineData("$HOME/Notes", "/Notes")]
    [InlineData("${HOME}/Notes", "/Notes")]
    public void TheHomeFolder_MayBeWrittenAsInAShell(string entered, string below)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Assert.Equal(home + below, new NotesWidgetSettings { Directory = entered }.GetDirectory());
    }

    [OnLinuxFact]
    public void TheDefaultFolder_IsAFullPathAlsoWhereDocumentsDoNotExistYet() =>
        Assert.True(Path.IsPathRooted(new NotesWidgetSettings().GetDirectory()));

    private string InDirectory(string path) => Path.Combine(_directory, path);
}

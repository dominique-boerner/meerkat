using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Linux.Tests.Notes;

public sealed class LinuxNoteTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly FileNoteStore _store;

    public LinuxNoteTests()
    {
        var settings = new InMemoryWidgetSettingsStore();
        settings.Save("notes", new NotesWidgetSettings { Directory = _directory.File("Notes") });
        _store = new FileNoteStore(new NotesSettingsSource(settings)) { Trash = new FreedesktopTrash(_directory.File("Trash")) };
    }

    public void Dispose()
    {
        _store.Dispose();
        _directory.Dispose();
    }

    [Theory]
    [InlineData("a:b")]
    [InlineData("what?")]
    [InlineData("a*b")]
    [InlineData("<a>")]
    [InlineData("a|b")]
    [InlineData("say \"x\"")]
    [InlineData("sub/folder")]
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

    [Fact]
    public void AName_TooLongForTheFileSystem_IsRefusedAndNotThrown()
    {
        _store.Write("Ideas", "text");

        // Fewer than 255 characters, but more than 255 bytes.
        Assert.False(_store.Rename("Ideas", new string('ü', 140)));
    }

    [Fact]
    public void Names_ThatDifferOnlyInCase_DoNotExistSideBySide()
    {
        _store.Write("Ideas", "text");
        _store.Write("Other", "text");

        Assert.False(_store.Rename("Other", "IDEAS"));
        Assert.True(_store.Rename("Ideas", "ideas"));
        Assert.Equal(["Other", "ideas"], _store.List().Select(note => note.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ADeletedNote_GoesToTheTrashAndCanBeRestored()
    {
        _store.Write("Grüße 1", "first");
        _store.Delete("Grüße 1");
        _store.Write("Grüße 1", "second");
        _store.Delete("Grüße 1");

        Assert.Empty(_store.List());
        Assert.Equal("first", File.ReadAllText(_directory.File("Trash/files/Grüße 1.md")));
        Assert.Equal("second", File.ReadAllText(_directory.File("Trash/files/Grüße 1.2.md")));

        var record = File.ReadAllLines(_directory.File("Trash/info/Grüße 1.md.trashinfo"));
        Assert.Equal("[Trash Info]", record[0]);
        Assert.Equal($"Path={_directory.Path}/Notes/Gr%C3%BC%C3%9Fe%201.md", record[1]);
        Assert.Matches(@"^DeletionDate=\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$", record[2]);
    }

    [Fact]
    public void AFileThatCannotBeMoved_LeavesNoRecordInTheTrash()
    {
        var trash = new FreedesktopTrash(_directory.File("Trash"));

        Assert.Throws<FileNotFoundException>(() => trash.Move(_directory.File("gone.md")));

        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory.File("Trash/info")));
    }

    [Theory]
    [InlineData("~", "")]
    [InlineData("~/Notes", "/Notes")]
    [InlineData("$HOME/Notes", "/Notes")]
    [InlineData("${HOME}/Notes", "/Notes")]
    public void TheHomeFolder_MayBeWrittenAsInAShell(string entered, string below)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Assert.Equal(home + below, new NotesWidgetSettings { Directory = entered }.GetDirectory());
    }

    [Fact]
    public void TheDefaultFolder_IsAFullPathAlsoWhereDocumentsDoNotExistYet() =>
        Assert.True(Path.IsPathRooted(new NotesWidgetSettings().GetDirectory()));
}

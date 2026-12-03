using System.IO;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Tests.Notes;

public sealed class FileNoteStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"), "Notes");
    private readonly FileNoteStore _store;

    public FileNoteStoreTests()
    {
        var settings = new InMemoryWidgetSettingsStore();
        settings.Save("notes", new NotesWidgetSettings { Directory = _folder });
        _store = new FileNoteStore(new NotesSettingsSource(settings));
    }

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);
    }

    [Fact]
    public void Notes_AreMarkdownFilesInTheFolder()
    {
        Assert.Empty(_store.List());
        Assert.Null(_store.Read("Ideas"));

        _store.Write("Ideas", "# Ideas\n\nGrüße – ß\n");

        Assert.Equal("# Ideas\n\nGrüße – ß\n", _store.Read("Ideas"));
        Assert.Equal(["Ideas"], _store.List().Select(note => note.Name));
        Assert.True(File.Exists(Path.Combine(_folder, "Ideas.md")));
        Assert.Equal(Path.Combine("Notes", "Ideas.md"), _store.GetDisplayPath("Ideas"));
    }

    [Fact]
    public void Write_KeepsTheLineBreaksAFileCameWith()
    {
        var unixFile = Path.Combine(_folder, "unix.md");
        Directory.CreateDirectory(_folder);
        File.WriteAllText(unixFile, "a\nb\n");

        _store.Write("unix", "a\nb\nc\n");
        _store.Write("new", "a\nb\n");

        Assert.Equal("a\nb\nc\n", File.ReadAllText(unixFile));

        // A new file gets the line breaks of the system it is written on.
        Assert.Equal($"a{Environment.NewLine}b{Environment.NewLine}", File.ReadAllText(Path.Combine(_folder, "new.md")));
        Assert.Equal("a\nb\n", _store.Read("new"));
    }

    [Fact]
    public void Rename_RefusesTakenAndInvalidNames()
    {
        _store.Write("Ideas", "text");
        _store.Write("Other", "text");

        Assert.False(_store.Rename("Ideas", "Other"));
        Assert.False(_store.Rename("Ideas", @"sub\folder"));
        Assert.False(_store.Rename("Ideas", string.Empty));
        Assert.True(_store.Rename("Ideas", "ideas"));
        Assert.True(_store.Rename("ideas", "Plans"));

        Assert.Equal(["Other", "Plans"], _store.List().Select(note => note.Name).Order());
    }

    [Fact]
    public void Folders_AreSubfoldersWithTheNotesInThem()
    {
        _store.Write("Ideas", "at the top");
        _store.Write("Work/Clients/Acme", "notes");
        Assert.True(_store.CreateFolder("Private"));

        // What other tools keep next to the notes is none of the widget's business.
        Directory.CreateDirectory(Path.Combine(_folder, ".obsidian"));
        File.WriteAllText(Path.Combine(_folder, ".obsidian", "workspace.md"), "not a note");

        // Elsewhere a folder is hidden by the dot in front of its name only.
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(Directory.CreateDirectory(Path.Combine(_folder, "Hidden")).FullName, FileAttributes.Directory | FileAttributes.Hidden);
        }

        Assert.Equal(["Ideas", "Work/Clients/Acme"], _store.List().Select(note => note.Name).Order());
        Assert.Equal(["Private", "Work", "Work/Clients"], _store.ListFolders().Order());
        Assert.Equal("notes", _store.Read("Work/Clients/Acme"));
        Assert.True(File.Exists(Path.Combine(_folder, "Work", "Clients", "Acme.md")));
        Assert.Equal(Path.Combine("Notes", "Work", "Clients", "Acme.md"), _store.GetDisplayPath("Work/Clients/Acme"));

        Assert.False(_store.CreateFolder("Private"));
        Assert.False(_store.CreateFolder("../Outside"));
        Assert.False(_store.CreateFolder(".hidden"));
    }

    [Fact]
    public void Rename_MovesANoteToAnotherFolder()
    {
        _store.Write("Ideas", "text");
        _store.Write("Work/Ideas", "another text");

        Assert.False(_store.Rename("Ideas", "Work/Ideas"));
        Assert.False(_store.Rename("Ideas", "../Ideas"));
        Assert.True(_store.Rename("Ideas", "Private/Plans/Ideas"));

        Assert.Equal("text", _store.Read("Private/Plans/Ideas"));
        Assert.Null(_store.Read("Ideas"));
    }

    [Fact]
    public void RenameFolder_RenamesAndMovesItWithWhatIsInIt()
    {
        _store.Write("Work/Clients/Acme", "notes");
        _store.CreateFolder("Private");

        Assert.False(_store.RenameFolder("Work", "Private"));
        Assert.False(_store.RenameFolder("Work", "Work/Clients/Work"));
        Assert.False(_store.RenameFolder("Work", "a:b"));
        Assert.True(_store.RenameFolder("Work", "work"));
        Assert.Equal(["work"], new DirectoryInfo(_folder).GetDirectories("w*").Select(directory => directory.Name));
        Assert.True(_store.RenameFolder("work", "Job"));
        Assert.True(_store.RenameFolder("Job/Clients", "Private/Clients"));

        Assert.Equal(["Job", "Private", "Private/Clients"], _store.ListFolders().Order());
        Assert.Equal("notes", _store.Read("Private/Clients/Acme"));
    }

    [Fact]
    public async Task Changed_IsRaisedWhenAnotherProgramAddsAFolderOrWritesInOne()
    {
        _store.Write("Work/Ideas", "text");
        var changed = new TaskCompletionSource();
        _store.Changed += (_, _) => changed.TrySetResult();

        Directory.CreateDirectory(Path.Combine(_folder, "Private"));
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));

        changed = new TaskCompletionSource();
        await File.WriteAllTextAsync(Path.Combine(_folder, "Work", "Ideas.md"), "changed elsewhere");
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Changed_IsRaisedWhenAnotherProgramWritesAFile()
    {
        _store.Write("Ideas", "text");
        var changed = new TaskCompletionSource();
        _store.Changed += (_, _) => changed.TrySetResult();

        await File.WriteAllTextAsync(Path.Combine(_folder, "Ideas.md"), "changed elsewhere");

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}

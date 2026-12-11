using System.Security.Principal;
using System.Text;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Tests.Notes;

/// <summary>
/// What the notes do with the recycle bin of Windows: a note or a folder that is deleted is not gone,
/// it lies in the bin under the place it came from, with all that was in it. The tests look into the
/// bin of whoever runs them and take out again what they put there.
/// </summary>
public sealed class WindowsNoteTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("meerkat-notes-").FullName;
    private readonly FileNoteStore _store;

    public WindowsNoteTests()
    {
        var settings = new InMemoryWidgetSettingsStore();
        settings.Save("notes", new NotesWidgetSettings { Directory = Path.Combine(_directory, "Notes") });
        _store = new FileNoteStore(new NotesSettingsSource(settings));
    }

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [OnWindowsFact]
    public void ADeletedNote_LiesInTheRecycleBinWithWhatItSaid()
    {
        _store.Write("Grüße 1", "kept");
        var file = _store.GetFilePath("Grüße 1");

        _store.Delete("Grüße 1");

        Assert.Empty(_store.List());
        Assert.False(File.Exists(file));
        using var binned = Binned.Find(file);
        Assert.NotNull(binned);
        Assert.Equal("kept", File.ReadAllText(binned.Content));
    }

    [OnWindowsFact]
    public void ADeletedFolder_LiesInTheRecycleBinWithAllThatIsInIt()
    {
        _store.Write("Work/Clients/Acme", "notes");
        var folder = Path.Combine(_directory, "Notes", "Work");
        File.WriteAllText(Path.Combine(folder, ".hidden"), "of another program");

        _store.DeleteFolder("Work");

        Assert.Empty(_store.ListFolders());
        Assert.False(Directory.Exists(folder));
        using var binned = Binned.Find(folder);
        Assert.NotNull(binned);
        Assert.Equal("notes", File.ReadAllText(Path.Combine(binned.Content, "Clients", "Acme.md")));
        Assert.Equal("of another program", File.ReadAllText(Path.Combine(binned.Content, ".hidden")));
    }

    [OnWindowsFact]
    public void DeletingWhatIsNotThere_DoesNothing()
    {
        _store.Write("stays", "text");

        _store.Delete("never written");
        _store.DeleteFolder("Never made");
        _store.DeleteFolder("../outside");

        Assert.Equal(["stays"], _store.List().Select(note => note.Name));
    }

    /// <summary>
    /// What the recycle bin holds of one deletion. Windows keeps two entries with the same random name:
    /// "$R…" is what was deleted, "$I…" is a record that ends with the path it came from. Disposing takes
    /// both out of the bin, so that a test leaves nothing behind there.
    /// </summary>
    private sealed class Binned(string content, string record) : IDisposable
    {
        public string Content { get; } = content;

        public static Binned? Find(string original)
        {
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }

            var bin = Path.Combine(Path.GetPathRoot(original)!, "$Recycle.Bin", WindowsIdentity.GetCurrent().User!.Value);
            if (!Directory.Exists(bin))
            {
                return null;
            }

            foreach (var record in Directory.EnumerateFiles(bin, "$I*"))
            {
                if (string.Equals(CameFrom(record), original, StringComparison.OrdinalIgnoreCase))
                {
                    return new Binned(Path.Combine(bin, "$R" + Path.GetFileName(record)[2..]), record);
                }
            }

            return null;
        }

        public void Dispose()
        {
            if (Directory.Exists(Content))
            {
                Directory.Delete(Content, recursive: true);
            }
            else
            {
                File.Delete(Content);
            }

            File.Delete(record);
        }

        /// <summary>The record: a version, the size and the time of the deletion, eight bytes each, then the length of the path and the path.</summary>
        private static string? CameFrom(string record)
        {
            try
            {
                var bytes = File.ReadAllBytes(record);
                if (bytes.Length < 28 || BitConverter.ToInt64(bytes, 0) != 2)
                {
                    return null;
                }

                var length = BitConverter.ToInt32(bytes, 24);
                return Encoding.Unicode.GetString(bytes, 28, Math.Min(length * 2, bytes.Length - 28)).TrimEnd('\0');
            }
            catch (IOException)
            {
                // The record of somebody else's deletion that is being written right now.
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}

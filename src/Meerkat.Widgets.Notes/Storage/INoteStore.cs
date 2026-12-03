namespace Meerkat.Widgets.Notes.Storage;

/// <param name="Name">
/// The path of the file below the folder of the notes, without extension and with "/" between its parts
/// (see <see cref="NotePath"/>); its last part is also the title of the note.
/// </param>
public sealed record NoteInfo(string Name, DateTime LastModified);

/// <summary>
/// The notes as the widget sees them: named Markdown texts, with line breaks normalized to "\n", sorted
/// into folders that may hold further folders.
/// </summary>
public interface INoteStore
{
    /// <summary>Raised when notes or folders were added, removed or changed, possibly by another program and on any thread.</summary>
    event EventHandler? Changed;

    /// <summary>The notes of all folders.</summary>
    IReadOnlyList<NoteInfo> List();

    /// <summary>The folders at every depth, as paths like the names of the notes; the empty ones are among them.</summary>
    IReadOnlyList<string> ListFolders();

    /// <summary>Returns null if the note does not exist.</summary>
    string? Read(string name);

    /// <summary>Writes a note, creating the folders its name leads through.</summary>
    void Write(string name, string text);

    /// <summary>
    /// Gives a note another name, which moves it if the new name is in another folder. Returns false if
    /// the new name is taken or not usable as a file name.
    /// </summary>
    bool Rename(string name, string newName);

    void Delete(string name);

    /// <summary>Returns false if there is such a folder already or the path is not usable.</summary>
    bool CreateFolder(string path);

    /// <summary>
    /// Gives a folder another path, with everything in it: a new name, another place, or both. Returns
    /// false if the new path is taken, not usable, or inside the folder itself.
    /// </summary>
    bool RenameFolder(string path, string newPath);

    /// <summary>Deletes a folder with everything in it.</summary>
    void DeleteFolder(string path);

    /// <summary>Path of the note as shown to the user, e.g. "Notes\scratchpad.md".</summary>
    string GetDisplayPath(string name);

    /// <summary>The full path of the file of a note, for whoever reads or changes it without the widget.</summary>
    string GetFilePath(string name);

    void OpenInEditor(string name);

    /// <summary>Shows a folder in the file manager; <see cref="NotePath.Root"/> for the folder of the notes itself.</summary>
    void OpenFolder(string path);
}

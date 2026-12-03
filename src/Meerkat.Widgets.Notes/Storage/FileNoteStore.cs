using System.IO;
using System.Text;
using Meerkat.Abstractions;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Settings;
using Microsoft.VisualBasic.FileIO;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>
/// Keeps every note as a Markdown file in one folder, so the notes can be read, edited, synchronized and
/// backed up with any other tool.
/// </summary>
public sealed class FileNoteStore : INoteStore, IDisposable
{
    private const string Extension = ".md";

    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly NotesSettingsSource _settings;
    private FileSystemWatcher? _watcher;

    public FileNoteStore(NotesSettingsSource settings)
    {
        _settings = settings;
        _settings.Changed += (_, _) =>
        {
            // The folder may have changed; the next access watches the new one.
            StopWatching();
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Changed;

    private string Folder => _settings.Current.GetDirectory();

    /// <summary>Where deleted notes go outside Windows; tests put it elsewhere.</summary>
    internal FreedesktopTrash? Trash { get; init; }

    public IReadOnlyList<NoteInfo> List()
    {
        EnsureFolder();
        return [.. new DirectoryInfo(Folder)
            .EnumerateFiles("*" + Extension)
            .Select(file => new NoteInfo(Path.GetFileNameWithoutExtension(file.Name), file.LastWriteTime))];
    }

    public string? Read(string name)
    {
        var path = GetPath(name);
        return File.Exists(path) ? MarkdownDocument.Normalize(File.ReadAllText(path)) : null;
    }

    public void Write(string name, string text)
    {
        EnsureFolder();
        var path = GetPath(name);

        // Files keep the line breaks they came with, so a note edited elsewhere does not change as a whole.
        // A new one gets those of the system.
        var usesUnixLineBreaks = File.Exists(path) && File.ReadAllText(path) is { Length: > 0 } existing
            ? !existing.Contains("\r\n", StringComparison.Ordinal)
            : !OperatingSystem.IsWindows();
        var normalized = MarkdownDocument.Normalize(text);
        File.WriteAllText(path, usesUnixLineBreaks ? normalized : normalized.Replace("\n", "\r\n"), Utf8WithoutBom);
    }

    public bool Rename(string name, string newName)
    {
        if (newName.Length == 0 || newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || newName.EndsWith('.'))
        {
            return false;
        }

        // Folders of notes are often synchronized with Windows, so a name it could not have is refused everywhere.
        if (!OperatingSystem.IsWindows() && (!PortableFileNames.IsAllowedOnWindows(newName, Extension) || HasNamesake(name, newName)))
        {
            return false;
        }

        var target = GetPath(newName);

        // Changing only the letter case addresses the same file on Windows and must still be possible.
        if (File.Exists(target) && !string.Equals(name, newName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        File.Move(GetPath(name), target);
        return true;
    }

    public void Delete(string name)
    {
        var path = GetPath(name);
        if (File.Exists(path))
        {
            // The recycle bin makes a deletion by mistake recoverable without asking for confirmation.
            if (OperatingSystem.IsWindows())
            {
                FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            else
            {
                // Microsoft.VisualBasic knows the recycle bin of Windows only.
                (Trash ?? FreedesktopTrash.ForCurrentUser()).Move(path);
            }
        }
    }

    public string GetDisplayPath(string name) => Path.Combine(Path.GetFileName(Path.TrimEndingDirectorySeparator(Folder)), name + Extension);

    public void OpenInEditor(string name)
    {
        var path = GetPath(name);
        if (File.Exists(path))
        {
            DesktopOpen.Open(path);
        }
    }

    public void OpenFolder()
    {
        EnsureFolder();
        DesktopOpen.Open(Folder);
    }

    public void Dispose() => StopWatching();

    private string GetPath(string name) => Path.Combine(Folder, name + Extension);

    // Where letter case tells files apart, "Ideas" and "ideas" could exist side by side, which Windows cannot hold.
    private bool HasNamesake(string name, string newName) => List().Any(note =>
        !string.Equals(note.Name, name, StringComparison.Ordinal)
        && string.Equals(note.Name, newName, StringComparison.OrdinalIgnoreCase));

    private void EnsureFolder()
    {
        Directory.CreateDirectory(Folder);
        if (_watcher is not null)
        {
            return;
        }

        _watcher = new FileSystemWatcher(Folder, "*" + Extension)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
        };
        _watcher.Changed += OnFileEvent;
        _watcher.Created += OnFileEvent;
        _watcher.Deleted += OnFileEvent;
        _watcher.Renamed += OnFileEvent;
        _watcher.EnableRaisingEvents = true;
    }

    private void StopWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}

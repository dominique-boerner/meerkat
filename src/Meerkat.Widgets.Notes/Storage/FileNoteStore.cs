using System.IO;
using System.Text;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Settings;
using Microsoft.VisualBasic.FileIO;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>
/// Keeps every note as a Markdown file in one folder and its subfolders, so the notes can be read, edited,
/// synchronized and backed up with any other tool.
/// </summary>
public sealed class FileNoteStore : INoteStore, IDisposable
{
    private const string Extension = ".md";

    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    // Hidden folders belong to other tools. Links to other folders are left out as well: one that leads
    // back up would never end.
    private static readonly EnumerationOptions ShownFolders = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
    };

    private static readonly EnumerationOptions AllFiles = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
    };

    private readonly NotesSettingsSource _settings;
    private FileSystemWatcher? _watcher;
    private FileSystemWatcher? _folderWatcher;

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

    /// <summary>Where deleted notes go on Linux, and on macOS for tests, which put it elsewhere.</summary>
    internal FreedesktopTrash? Trash { get; init; }

    /// <summary>What opens a note or a folder; tests put something in its place that opens nothing.</summary>
    internal Action<string> Opener { get; init; } = DesktopFiles.Open;

    public IReadOnlyList<NoteInfo> List()
    {
        EnsureFolder();
        var root = new DirectoryInfo(Folder);
        return [.. EnumerateFolders(root, NotePath.Root)
            .Prepend((Directory: root, Path: NotePath.Root))
            .SelectMany(folder => folder.Directory
                .EnumerateFiles("*" + Extension, AllFiles)
                .Where(file => !IsLink(file))
                .Select(file => new NoteInfo(NotePath.Combine(folder.Path, Path.GetFileNameWithoutExtension(file.Name)), file.LastWriteTime)))];
    }

    public IReadOnlyList<string> ListFolders()
    {
        EnsureFolder();
        return [.. EnumerateFolders(new DirectoryInfo(Folder), NotePath.Root).Select(folder => folder.Path)];
    }

    public string? Read(string name)
    {
        var path = GetPath(name);
        return File.Exists(path) && !LeadsThroughLink(name) ? MarkdownDocument.Normalize(File.ReadAllText(path)) : null;
    }

    public void Write(string name, string text)
    {
        EnsureFolder();
        var path = GetPath(name);
        if (LeadsThroughLink(name))
        {
            throw new IOException($"'{path}' is a link or lies behind one. Meerkat does not write through a link.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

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
        if (!NotePath.IsValid(newName))
        {
            return false;
        }

        // Folders of notes are often synchronized with Windows, so a name it could not have is refused everywhere.
        if (!OperatingSystem.IsWindows() && (!CanBeNamedOnWindows(name, newName, Extension) || HasNamesake(name, newName)))
        {
            return false;
        }

        var target = GetPath(newName);

        // Changing only the letter case addresses the same file on Windows and must still be possible.
        if (File.Exists(target) && !string.Equals(name, newName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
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
            else if (OperatingSystem.IsMacOS() && Trash is null)
            {
                MacTrash.Move(path);
            }
            else
            {
                // Microsoft.VisualBasic knows the recycle bin of Windows only.
                (Trash ?? FreedesktopTrash.ForCurrentUser()).Move(path);
            }
        }
    }

    public bool CreateFolder(string path)
    {
        if (!NotePath.IsValid(path) || Directory.Exists(GetFolderPath(path)) || File.Exists(GetFolderPath(path)))
        {
            return false;
        }

        if (!OperatingSystem.IsWindows() && (!CanBeNamedOnWindows(null, path, string.Empty) || HasNamesakeFolder(null, path)))
        {
            return false;
        }

        EnsureFolder();
        Directory.CreateDirectory(GetFolderPath(path));
        return true;
    }

    public bool RenameFolder(string path, string newPath)
    {
        // The same folder in other letters; where the case tells folders apart, only its own name may differ.
        var isSameFolder = string.Equals(path, newPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(NotePath.Folder(path), NotePath.Folder(newPath), NotePath.Comparison);
        if (!NotePath.IsValid(newPath) || (!isSameFolder && NotePath.IsWithin(newPath, path)))
        {
            return false;
        }

        if (!OperatingSystem.IsWindows() && (!CanBeNamedOnWindows(path, newPath, string.Empty) || HasNamesakeFolder(path, newPath)))
        {
            return false;
        }

        var source = GetFolderPath(path);
        var target = GetFolderPath(newPath);
        if (isSameFolder)
        {
            // Changing only the letter case addresses the same folder on Windows, which may refuse to move
            // a folder onto itself; by way of a name in between it is two moves it accepts.
            var between = source + "~" + Guid.NewGuid().ToString("N")[..8];
            Directory.Move(source, between);
            Directory.Move(between, target);
            return true;
        }

        if (Directory.Exists(target) || File.Exists(target))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Directory.Move(source, target);
        return true;
    }

    public void DeleteFolder(string path)
    {
        var folder = GetFolderPath(path);
        if (NotePath.IsValid(path) && Directory.Exists(folder))
        {
            // As with a note: the recycle bin gives back what was deleted by mistake, with all that was in it.
            if (OperatingSystem.IsWindows())
            {
                FileSystem.DeleteDirectory(folder, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            else if (OperatingSystem.IsMacOS() && Trash is null)
            {
                MacTrash.Move(folder);
            }
            else
            {
                (Trash ?? FreedesktopTrash.ForCurrentUser()).Move(folder);
            }
        }
    }

    public string GetDisplayPath(string name) => Path.Combine(Path.GetFileName(Path.TrimEndingDirectorySeparator(Folder)), ToFileSystem(name) + Extension);

    public string GetFilePath(string name) => GetPath(name);

    public void OpenInEditor(string name)
    {
        var path = GetPath(name);
        if (File.Exists(path) && !LeadsThroughLink(name))
        {
            Opener(path);
        }
    }

    public void OpenFolder(string path)
    {
        EnsureFolder();
        var folder = path.Length == 0 ? Folder : GetFolderPath(path);
        if ((path.Length == 0 || NotePath.IsValid(path)) && !DesktopFiles.IsApp(path, OperatingSystem.IsMacOS()) && Directory.Exists(folder))
        {
            Opener(folder);
        }
    }

    public void Dispose() => StopWatching();

    private static IEnumerable<(DirectoryInfo Directory, string Path)> EnumerateFolders(DirectoryInfo parent, string parentPath)
    {
        foreach (var directory in parent.EnumerateDirectories("*", ShownFolders))
        {
            // What starts with a dot is hidden by convention and belongs to other tools, such as ".git" or ".obsidian".
            // An app of macOS is a folder too, but one that is started when it is opened.
            if (directory.Name.StartsWith('.') || DesktopFiles.IsApp(directory.Name, OperatingSystem.IsMacOS()))
            {
                continue;
            }

            var path = NotePath.Combine(parentPath, directory.Name);
            yield return (directory, path);
            foreach (var nested in EnumerateFolders(directory, path))
            {
                yield return nested;
            }
        }
    }

    // Only a link has a target: a file that a cloud drive has not fetched yet is a reparse point as well and
    // stays a note. The target takes a call to the system, so only a reparse point is asked for it.
    private static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.LinkTarget is not null;

    private static string ToFileSystem(string path) => path.Replace(NotePath.Separator, Path.DirectorySeparatorChar);

    private string GetPath(string name) => Path.Combine(Folder, ToFileSystem(name) + Extension);

    private string GetFolderPath(string path) => Path.Combine(Folder, ToFileSystem(path));

    // A link is no note, and what lies in a linked folder is none either. It may lead to a file outside the
    // folder, which would be read and written in its place, or to a program, which the desktop starts when it
    // is asked to open the link. The folder of the notes itself may be a link: the user chose it.
    private bool LeadsThroughLink(string name)
    {
        if (IsLink(new FileInfo(GetPath(name))))
        {
            return true;
        }

        for (var folder = NotePath.Folder(name); folder.Length > 0; folder = NotePath.Folder(folder))
        {
            if (IsLink(new DirectoryInfo(GetFolderPath(folder))))
            {
                return true;
            }
        }

        return false;
    }

    // Where letter case tells files apart, "Ideas" and "ideas" could exist side by side, which Windows cannot hold.
    private bool HasNamesake(string name, string newName) => List().Any(note =>
        !string.Equals(note.Name, name, StringComparison.Ordinal)
        && string.Equals(note.Name, newName, StringComparison.OrdinalIgnoreCase));

    private bool HasNamesakeFolder(string? path, string newPath) => ListFolders().Any(folder =>
        !string.Equals(folder, path, StringComparison.Ordinal)
        && string.Equals(folder, newPath, StringComparison.OrdinalIgnoreCase));

    // What is given a name or created has to be possible on Windows. What is there already is taken as it
    // is, so that it can still be moved around: folders on the way, and a name that stays what it was.
    private bool CanBeNamedOnWindows(string? path, string newPath, string extension)
    {
        for (var folder = NotePath.Folder(newPath); folder.Length > 0 && !Directory.Exists(GetFolderPath(folder)); folder = NotePath.Folder(folder))
        {
            if (!PortableFileNames.IsAllowedOnWindows(NotePath.Leaf(folder), string.Empty))
            {
                return false;
            }
        }

        var leaf = NotePath.Leaf(newPath);
        return (path is not null && leaf == NotePath.Leaf(path)) || PortableFileNames.IsAllowedOnWindows(leaf, extension);
    }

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
            IncludeSubdirectories = true,
        };
        _watcher.Changed += OnFileEvent;
        _watcher.Created += OnFileEvent;
        _watcher.Deleted += OnFileEvent;
        _watcher.Renamed += OnFileEvent;
        _watcher.EnableRaisingEvents = true;

        // Folders have no extension to filter by, so they are watched on their own, by their names only.
        _folderWatcher = new FileSystemWatcher(Folder)
        {
            NotifyFilter = NotifyFilters.DirectoryName,
            IncludeSubdirectories = true,
        };
        _folderWatcher.Created += OnFileEvent;
        _folderWatcher.Deleted += OnFileEvent;
        _folderWatcher.Renamed += OnFileEvent;
        _folderWatcher.EnableRaisingEvents = true;
    }

    private void StopWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
        _folderWatcher?.Dispose();
        _folderWatcher = null;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}

using System.IO;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Tests.Notes;

internal sealed class InMemoryNoteStore : INoteStore
{
    private readonly Dictionary<string, (string Text, DateTime Modified)> _notes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? Changed;

    /// <summary>Used as modification time of whatever is written next.</summary>
    public DateTime Now { get; set; } = new(2026, 11, 27, 15, 42, 0);

    public string? OpenedInEditor { get; private set; }

    public bool FailWrites { get; set; }

    public IReadOnlyList<NoteInfo> List() => [.. _notes.Select(note => new NoteInfo(note.Key, note.Value.Modified))];

    public IReadOnlyList<string> ListFolders() => [.. _folders];

    public string? Read(string name) => _notes.TryGetValue(name, out var note) ? note.Text : null;

    public void Write(string name, string text)
    {
        if (FailWrites)
        {
            throw new IOException("The disk is full.");
        }

        _notes[name] = (text, Now);
        AddFolders(NotePath.Folder(name));
    }

    /// <summary>Changes a note the way another program would: behind the widget's back, then announced.</summary>
    public void ChangeExternally(string name, string text)
    {
        _notes[name] = (text, Now);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool Rename(string name, string newName)
    {
        if (_notes.ContainsKey(newName) || !NotePath.IsValid(newName))
        {
            return false;
        }

        _notes[newName] = _notes[name];
        _notes.Remove(name);
        AddFolders(NotePath.Folder(newName));
        return true;
    }

    public void Delete(string name) => _notes.Remove(name);

    public bool CreateFolder(string path)
    {
        if (!NotePath.IsValid(path) || _folders.Contains(path))
        {
            return false;
        }

        AddFolders(path);
        return true;
    }

    public bool RenameFolder(string path, string newPath)
    {
        if (!NotePath.IsValid(newPath) || _folders.Contains(newPath) || NotePath.IsWithin(newPath, path))
        {
            return false;
        }

        foreach (var folder in _folders.Where(folder => NotePath.IsWithin(folder, path)).ToList())
        {
            _folders.Remove(folder);
            _folders.Add(NotePath.Rebase(folder, path, newPath));
        }

        foreach (var name in _notes.Keys.Where(name => NotePath.IsWithin(NotePath.Folder(name), path)).ToList())
        {
            _notes[NotePath.Rebase(name, path, newPath)] = _notes[name];
            _notes.Remove(name);
        }

        AddFolders(NotePath.Folder(newPath));
        return true;
    }

    public void DeleteFolder(string path)
    {
        _folders.RemoveWhere(folder => NotePath.IsWithin(folder, path));
        foreach (var name in _notes.Keys.Where(name => NotePath.IsWithin(NotePath.Folder(name), path)).ToList())
        {
            _notes.Remove(name);
        }
    }

    private void AddFolders(string folder)
    {
        for (var path = folder; path.Length > 0; path = NotePath.Folder(path))
        {
            _folders.Add(path);
        }
    }

    public string GetDisplayPath(string name) => $@"Notes\{name}.md";

    public string GetFilePath(string name) => $@"C:\Notes\{name.Replace('/', '\\')}.md";

    public void OpenInEditor(string name) => OpenedInEditor = name;

    public string? OpenedFolder { get; private set; }

    public void OpenFolder(string path) => OpenedFolder = path;
}

/// <summary>A clock that stands still until a test moves it, in the local time zone of the tests: UTC.</summary>
internal sealed class ManualTimeProvider(DateTime now) : TimeProvider
{
    public DateTime Now { get; set; } = now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new IdleTimer();

    private sealed class IdleTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

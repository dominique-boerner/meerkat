using System.IO;
using Meerkat.Abstractions;

namespace Meerkat.Widgets.Notes.Settings;

public enum CompletedTaskHandling
{
    /// <summary>Completed tasks move to the archive note.</summary>
    Archive,

    Delete,
}

public sealed class NotesWidgetSettings
{
    /// <summary>Folder with the notes; null selects "Meerkat\Notes" in the user's documents.</summary>
    public string? Directory { get; set; }

    public CompletedTaskHandling CompletedTasks { get; set; } = CompletedTaskHandling.Archive;

    /// <summary>Whether the tasks of the scratchpad are shown below the status bar.</summary>
    public bool PinTasks { get; set; }

    /// <summary>Last day (yyyy-MM-dd) on which completed tasks were tidied up; they are removed once the day changes.</summary>
    public string? LastCleanupDate { get; set; }

    /// <summary>The folders whose notes are listed on the page; every other folder is closed.</summary>
    public List<string> ExpandedFolders { get; set; } = [];

    /// <summary>How wide the list of the notes is on the page; null for the width it has to begin with.</summary>
    public double? ListWidth { get; set; }

    public string GetDirectory() => string.IsNullOrWhiteSpace(Directory)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Meerkat", "Notes")
        : Environment.ExpandEnvironmentVariables(Directory.Trim());
}

public sealed class NotesSettingsSource
{
    private readonly IWidgetSettingsStore _store;
    private NotesWidgetSettings? _current;

    public NotesSettingsSource(IWidgetSettingsStore store)
    {
        _store = store;

        // Settings changed from outside, such as in the settings file, replace what was loaded.
        store.Reloaded += (_, _) =>
        {
            _current = null;
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Changed;

    public NotesWidgetSettings Current => _current ??= _store.Load<NotesWidgetSettings>(NotesWidget.WidgetId);

    /// <summary>Persists a change made to <see cref="Current"/> in place, without announcing new settings.</summary>
    public void Save() => _store.Save(NotesWidget.WidgetId, Current);

    public void Update(NotesWidgetSettings settings)
    {
        _current = settings;
        _store.Save(NotesWidget.WidgetId, settings);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

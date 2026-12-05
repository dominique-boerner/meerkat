using Meerkat.Abstractions;
using Meerkat.Widgets.Notes.Settings;

namespace Meerkat.Views.Tests.Notes;

/// <summary>Keeps the settings of the notes for the length of a test.</summary>
internal sealed class NotesSettingsStore : IWidgetSettingsStore
{
    public NotesWidgetSettings Notes { get; private set; } = new() { LastCleanupDate = "2026-11-27" };

    public T Load<T>(string widgetId)
        where T : class, new() => (T)(object)Notes;

    public void Save<T>(string widgetId, T settings)
        where T : class
    {
        if (settings is NotesWidgetSettings notes)
        {
            Notes = notes;
        }
    }
}

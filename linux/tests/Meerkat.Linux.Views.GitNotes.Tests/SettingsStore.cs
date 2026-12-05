using Meerkat.Abstractions;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Notes.Settings;

namespace Meerkat.Linux.Views.GitNotes.Tests;

internal sealed class SettingsStore : IWidgetSettingsStore
{
    public GitWidgetSettings Git { get; private set; } = new();

    public NotesWidgetSettings Notes { get; private set; } = new() { LastCleanupDate = "2026-11-27" };

    public T Load<T>(string widgetId)
        where T : class, new() => (T)(typeof(T) == typeof(GitWidgetSettings) ? (object)Git : Notes);

    public void Save<T>(string widgetId, T settings)
        where T : class
    {
        if (settings is GitWidgetSettings git)
        {
            Git = git;
        }
        else if (settings is NotesWidgetSettings notes)
        {
            Notes = notes;
        }
    }
}

using Meerkat.Abstractions;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Views.Tests.Git;

/// <summary>Keeps the settings of the Git widget for the length of a test.</summary>
internal sealed class GitSettingsStore : IWidgetSettingsStore
{
    public GitWidgetSettings Git { get; private set; } = new();

    public T Load<T>(string widgetId)
        where T : class, new() => (T)(object)Git;

    public void Save<T>(string widgetId, T settings)
        where T : class
    {
        if (settings is GitWidgetSettings git)
        {
            Git = git;
        }
    }
}

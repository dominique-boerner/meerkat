using Meerkat.Abstractions;

namespace Meerkat.Views.Tests;

// Hidden, so that no widget checks on its own: the tests put every state there themselves.
internal sealed class FakeOverlay : IOverlayState, IOverlayCommands
{
    public bool IsVisible => false;

    public bool IsPanelOpen => false;

    public string PanelHotkeyText => "Ctrl+Alt+M";

    public List<Uri> Opened { get; } = [];

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public void OpenSettings()
    {
    }

    public void OpenUrl(Uri url) => Opened.Add(url);
}

internal sealed class FakeStore : IWidgetSettingsStore, IWidgetSecretStore
{
    private readonly Dictionary<string, object> _settings = [];

    public T Load<T>(string widgetId)
        where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

    public void Save<T>(string widgetId, T settings)
        where T : class => _settings[widgetId] = settings;

    public string? Read(string key) => null;

    public void Write(string key, string secret)
    {
    }

    public void Delete(string key)
    {
    }
}

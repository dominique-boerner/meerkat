using Meerkat.Abstractions;
using Meerkat.Widgets.Services.Checks;
using Meerkat.Widgets.Services.Settings;

namespace Meerkat.Views.Tests.Services;

// Hidden, so that the widget does not check on its own: the tests put every state there themselves.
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

internal sealed class FakeStore : IWidgetSettingsStore
{
    private readonly Dictionary<string, object> _settings = [];

    public T Load<T>(string widgetId)
        where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

    public void Save<T>(string widgetId, T settings)
        where T : class => _settings[widgetId] = settings;
}

internal sealed class FakeChecker : IServiceChecker
{
    public Task<ServiceCheck> CheckAsync(ServiceEndpoint endpoint, CancellationToken cancellationToken) =>
        Task.FromResult(new ServiceCheck(new ServiceState(WidgetSeverity.Ok, "Reachable"), 200, TimeSpan.FromMilliseconds(12), "{}"));
}

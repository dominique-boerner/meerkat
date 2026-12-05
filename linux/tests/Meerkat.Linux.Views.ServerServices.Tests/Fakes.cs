using System.Net;
using System.Net.NetworkInformation;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Programs;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Services.Checks;
using Meerkat.Widgets.Services.Settings;

namespace Meerkat.Linux.Views.ServerServices.Tests;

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

internal sealed class FakeProbe : IServerProbe
{
    public static HostSnapshot Snapshot(params Meerkat.Widgets.Server.Monitoring.ServiceState[] services) => new(
        "Ubuntu 24.04.5 LTS", TimeSpan.FromDays(41.5), 2.14, 1.87, 1.42, 8, new CpuTimes(1000, 900),
        32L << 30, 16L << 30, 500_000_000_000, 200_000_000_000, services, TimeSpan.FromMilliseconds(23));

    /// <summary>What checking a machine throws; null lets it answer.</summary>
    public Exception? Failure { get; set; }

    public Task<HostSnapshot> ProbeAsync(ServerHost host, HostKeyPolicy policy, CancellationToken cancellationToken, string? password = null) =>
        Failure is null ? Task.FromResult(Snapshot()) : Task.FromException<HostSnapshot>(Failure);

    public Task<HostSnapshot> TrustHostKeyAsync(ServerHost host, CancellationToken cancellationToken) => Task.FromResult(Snapshot());

    public void OpenTerminal(ServerHost host)
    {
    }
}

// Offers one action for machines that are off, as a plugin that wakes them would.
internal sealed class FakeOfflineActions : IWidgetMachineActions
{
    public int Runs { get; private set; }

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public IReadOnlyList<WidgetMachineActionOffer> For(WidgetMachine machine) =>
    [
        new("power", new WidgetMachineAction
        {
            Id = "on",
            Title = "Switch on",
            ShowOnOfflineCard = true,
            Run = (_, _) =>
            {
                Runs++;
                return Task.FromResult(WidgetActionResult.Success("Switched on."));
            },
        }),
    ];
}

// Starts nothing; what it was asked to start runs forever.
internal sealed class FakeLauncher : IProgramLauncher
{
    public List<string> Started { get; } = [];

    public Task<ProgramExit> Start(string program, IReadOnlyList<string> arguments)
    {
        // The one program there is no way to start.
        if (program == "missing")
        {
            throw new FileNotFoundException("There is no such program.");
        }

        Started.Add($"{program} {string.Join(' ', arguments)}");
        return new TaskCompletionSource<ProgramExit>().Task;
    }
}

// Offers the same actions for every machine.
internal sealed class FakeMachineActions(params WidgetMachineAction[] actions) : IWidgetMachineActions
{
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public IReadOnlyList<WidgetMachineActionOffer> For(WidgetMachine machine) =>
        [.. actions.Select(action => new WidgetMachineActionOffer("demo", action))];
}

internal sealed class FakeChecker : IServiceChecker
{
    public Task<ServiceCheck> CheckAsync(ServiceEndpoint endpoint, CancellationToken cancellationToken) =>
        Task.FromResult(new ServiceCheck(new Meerkat.Widgets.Services.Checks.ServiceState(WidgetSeverity.Ok, "Reachable"), 200, TimeSpan.FromMilliseconds(12), "{}"));
}

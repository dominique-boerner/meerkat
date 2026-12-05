using Meerkat.Ssh;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Settings;

namespace Meerkat.Views.Tests.Server;

internal sealed class FakeProbe : IServerProbe
{
    public static HostSnapshot Snapshot(params ServiceState[] services) => new(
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

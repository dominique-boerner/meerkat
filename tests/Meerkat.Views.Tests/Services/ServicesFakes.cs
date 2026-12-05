using Meerkat.Abstractions;
using Meerkat.Widgets.Services.Checks;
using Meerkat.Widgets.Services.Settings;

namespace Meerkat.Views.Tests.Services;

internal sealed class FakeChecker : IServiceChecker
{
    public Task<ServiceCheck> CheckAsync(ServiceEndpoint endpoint, CancellationToken cancellationToken) =>
        Task.FromResult(new ServiceCheck(new ServiceState(WidgetSeverity.Ok, "Reachable"), 200, TimeSpan.FromMilliseconds(12), "{}"));
}

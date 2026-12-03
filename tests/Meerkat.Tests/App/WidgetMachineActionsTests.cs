using System.IO;
using System.Windows;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

public sealed class WidgetMachineActionsTests : IDisposable
{
    private static readonly WidgetMachine Machine = new("nas", "My NAS", true);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));
    private readonly string _log;
    private readonly WidgetMachineActions _actions;

    public WidgetMachineActionsTests()
    {
        _log = Path.Combine(_directory, "errors.log");
        _actions = new WidgetMachineActions(new ErrorLog(_log));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void BeforeTheShellSaysWhatRuns_NothingIsOffered() => Assert.Empty(_actions.For(Machine));

    [Fact]
    public void Offers_NameTheirWidget_AndAFailingWidgetDoesNotTakeTheOthersWithIt()
    {
        _actions.Attach(() => [new Offering("broken", fails: true), new Silent(), new Offering("demo", fails: false)]);

        var offer = Assert.Single(_actions.For(Machine));

        Assert.Equal(("demo", "restart", "Restart on My NAS"), (offer.WidgetId, offer.Action.Id, offer.Action.Title));
        Assert.Contains("broken", File.ReadAllText(_log), StringComparison.Ordinal);
    }

    [Fact]
    public void Refresh_TellsWhoeverListens()
    {
        var told = 0;
        _actions.Changed += (_, _) => told++;

        _actions.Refresh();

        Assert.Equal(1, told);
    }

    private sealed class Silent : IOverlayWidget
    {
        public string Id => "silent";

        public string Title => "Silent";

        public FrameworkElement View => throw new NotSupportedException();

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Offering(string id, bool fails) : IOverlayWidget
    {
        public string Id => id;

        public string Title => id;

        public FrameworkElement View => throw new NotSupportedException();

        public IReadOnlyList<WidgetMachineAction> GetMachineActions(WidgetMachine machine) => fails
            ? throw new InvalidOperationException("broken")
            :
            [
                new()
                {
                    Id = "restart",
                    Title = $"Restart on {machine.Name}",
                    Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
                },
            ];

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

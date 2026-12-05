using System.Text.Json;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Server.ViewModels;

namespace Meerkat.Tests.Server;

public class ServerMayBeOffTests
{
    private readonly FakeServerProbe _probe = new();

    [Theory]
    [InlineData("ssh: connect to host 10.0.0.9 port 22: Connection timed out", true)]
    [InlineData("The connection timed out.", true)]
    [InlineData("ssh: connect to host 10.0.0.9 port 22: No route to host", true)]
    [InlineData("ssh: connect to host 10.0.0.9 port 22: Connection refused", true)]
    [InlineData("ssh: Could not resolve hostname nas.local: Name or service not known", true)]
    [InlineData("Connection reset by 10.0.0.9 port 22", true)]
    [InlineData("ops@10.0.0.9: Permission denied (publickey).", false)]
    [InlineData("Received disconnect from 10.0.0.9 port 22:2: Too many authentication failures", false)]
    [InlineData("Host key verification failed.", false)]
    [InlineData("'.' is not recognized as an internal or external command", false)]
    [InlineData("/home/me/.ssh/config: line 3: Bad configuration option: foo", false)]
    public void OnlyAFailureToConnect_CountsAsNoAnswer(string error, bool noAnswer) =>
        Assert.Equal(noAnswer, ServerProbe.ClassifyFailure(error).IsNoAnswer);

    [Fact]
    public async Task MachineThatMayBeOff_IsOffWithoutAlert()
    {
        var viewModel = Start(mayBeOff: true);
        var host = viewModel.Hosts[0];
        await viewModel.CheckAsync(host, CancellationToken.None);

        _probe.Enqueue("nas", NoAnswer());
        await viewModel.CheckAsync(host, CancellationToken.None);

        Assert.Equal(HostState.Off, host.State);
        Assert.True(host.IsOff);
        Assert.StartsWith("· off · last contact ", host.OffText);
        Assert.Equal(WidgetSeverity.Ok, host.Severity);
        Assert.Empty(viewModel.Alerts);
        Assert.Equal(new WidgetStatus("Server", "0/1", WidgetSeverity.Ok), viewModel.Status);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task StatusCountsEveryWatchedMachine_AlsoThoseThatAreOff()
    {
        var hosts = Enumerable.Range(1, 7)
            .Select(number => new ServerHost { Id = $"m{number}", Name = $"m{number}", Address = $"m{number}", MayBeOff = number > 3, IsPaused = number == 7 });
        var source = new ServerSettingsSource(new InMemoryWidgetSettingsStore());
        source.Current.Hosts.AddRange(hosts);
        var viewModel = new ServerWidgetViewModel(_probe, source, new FakeOverlayState(), new FakeOverlayCommands(), TimeProvider.System);
        viewModel.Start();
        foreach (var number in new[] { 4, 5, 6 })
        {
            _probe.Enqueue($"m{number}", NoAnswer());
        }

        foreach (var host in viewModel.Hosts.ToList())
        {
            await viewModel.CheckAsync(host, CancellationToken.None);
        }

        Assert.Equal(new WidgetStatus("Server", "3/6", WidgetSeverity.Ok), viewModel.Status);
        Assert.Empty(viewModel.Alerts);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task OtherMachine_IsStillAnErrorWhenItDoesNotAnswer()
    {
        var viewModel = Start(mayBeOff: false);
        _probe.Enqueue("nas", NoAnswer());

        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);

        Assert.Equal(HostState.Unreachable, viewModel.Hosts[0].State);
        Assert.Equal(WidgetSeverity.Error, viewModel.Status!.Severity);
        await viewModel.StopAsync();
    }

    [Theory]
    [InlineData(ProbeFailureKind.AuthenticationFailed, HostState.AuthenticationFailed)]
    [InlineData(ProbeFailureKind.HostKeyChanged, HostState.HostKeyChanged)]
    [InlineData(ProbeFailureKind.HostKeyUnknown, HostState.HostKeyUnknown)]
    [InlineData(ProbeFailureKind.Unsupported, HostState.Unreachable)]
    [InlineData(ProbeFailureKind.Unreachable, HostState.Unreachable)]
    public async Task ProblemsOfAMachineThatAnswersOrOfThisComputer_StayErrors(ProbeFailureKind kind, HostState expected)
    {
        var viewModel = Start(mayBeOff: true);
        _probe.Enqueue("nas", new ProbeException(kind, "no"));

        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);

        Assert.Equal(expected, viewModel.Hosts[0].State);
        Assert.Equal(WidgetSeverity.Error, Assert.Single(viewModel.Alerts).Severity);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task WhileItIsOn_ProblemsAreReported()
    {
        var viewModel = Start(mayBeOff: true);
        _probe.Enqueue("nas", FakeServerProbe.Snapshot(diskUsedPercent: 99, services: new ServiceState("docker", "failed")));

        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);

        Assert.Equal(2, viewModel.Alerts.Count);
        Assert.Equal(WidgetSeverity.Error, viewModel.Status!.Severity);

        // Switched off, what was wrong with it is not shouted about any more.
        _probe.Enqueue("nas", NoAnswer());
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Assert.Empty(viewModel.Alerts);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task CheckingAll_DoesNotCountAMachineThatIsOff()
    {
        var viewModel = Start(mayBeOff: true);
        _probe.Enqueue("nas", NoAnswer());
        var check = viewModel.Actions.Single(action => action.Id == ServerWidgetViewModel.CheckActionId);

        var result = await check.Run(null, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("The server is off", result.Message);
        await viewModel.StopAsync();
    }

    [Fact]
    public void SettingsOfBefore_LoadUnchanged()
    {
        var use = JsonSerializer.Deserialize<ServerMachineUse>("""{"MachineId":"nas","Services":["docker"],"IsPaused":true}""")!;

        Assert.False(use.MayBeOff);
        Assert.True(use.IsPaused);
        Assert.Equal(["docker"], use.Services);
    }

    [Fact]
    public void Form_StoresTheCheckbox()
    {
        var page = new ServerSettingsPageViewModel(
            new ServerWidgetSettings { Machines = [new() { MachineId = "nas" }] },
            [new SshMachine { Id = "nas", Address = "nas" }]);
        var changes = 0;
        page.Changed += (_, _) => changes++;

        page.Machines[0].MayBeOff = true;

        Assert.Equal(1, changes);
        Assert.True(page.ToSettings().Machines[0].MayBeOff);
    }

    private static ProbeException NoAnswer() => new(ProbeFailureKind.Unreachable, "SSH timeout") { IsNoAnswer = true };

    private ServerWidgetViewModel Start(bool mayBeOff)
    {
        var store = new InMemoryWidgetSettingsStore();
        var source = new ServerSettingsSource(store);
        source.Current.Hosts.Add(new ServerHost { Id = "nas", Name = "nas", Address = "nas", MayBeOff = mayBeOff });

        // Hidden, so that nothing is checked unless the test asks for it.
        var viewModel = new ServerWidgetViewModel(_probe, source, new FakeOverlayState(), new FakeOverlayCommands(), TimeProvider.System);
        viewModel.Start();
        return viewModel;
    }
}

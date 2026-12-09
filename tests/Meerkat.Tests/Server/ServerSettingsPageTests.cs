using System.IO;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Settings;

namespace Meerkat.Tests.Server;

/// <summary>The settings of the Server widget: what is watched on a machine, and what is refused.</summary>
public sealed class ServerSettingsPageTests
{
    private static readonly SshMachine Build = new() { Name = "build", Address = "build.example.org", User = "ci" };
    private static readonly SshMachine Prod = new() { Name = string.Empty, Address = "prod.example.org" };

    private readonly FakeServerProbe _probe = new();

    [Fact]
    public void AMachine_IsSummedUpByWhatIsWatchedOnIt()
    {
        var page = CreatePage(new ServerMachineUse { MachineId = Build.Id }, new ServerMachineUse { MachineId = Prod.Id });
        var build = page.Machines[0];

        // A machine without a name of its own goes by its address.
        Assert.Equal(("build", "ci@build.example.org"), (build.Name, build.Destination));
        Assert.Equal("prod.example.org", page.Machines[1].Name);
        Assert.Equal("no services", build.Summary);

        // Names may be separated the way people separate them, and what is stored is the names alone.
        build.ServicesText = " docker,nginx ;  postgresql ";
        Assert.Equal("docker, nginx, postgresql", build.Summary);
        Assert.Equal(["docker", "nginx", "postgresql"], build.ToUse().Services);

        build.IsPaused = true;
        Assert.Equal("paused", build.Summary);
        Assert.True(build.ToUse().IsPaused);
    }

    [Fact]
    public void EntriesThatMakeNoSense_ArePointedOutAndNotStored()
    {
        var page = CreatePage(new ServerMachineUse { MachineId = Build.Id });
        var build = page.Machines[0];
        var changes = 0;
        page.Changed += (_, _) => changes++;

        // A unit name becomes part of a command on the machine, so only plain names are taken.
        build.ServicesText = "docker; rm -rf /";
        Assert.False(build.IsValid);
        Assert.Contains("is not a valid systemd unit name", build.Error);

        build.ServicesText = "docker";
        Assert.True(build.IsValid);
        Assert.Equal(1, changes);

        build.DiskWarningPercent = 99;
        Assert.Equal("The yellow disk threshold must not be above the red one.", build.Error);
        build.DiskErrorPercent = double.NaN;
        Assert.False(build.IsValid);
        Assert.Equal(1, changes);

        // Equal thresholds are fine: the disk then turns red without having been yellow.
        build.DiskErrorPercent = 99;
        Assert.True(build.IsValid);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void WhileOneMachineIsNoGood_NothingIsStoredForTheOthersEither()
    {
        var page = CreatePage(new ServerMachineUse { MachineId = Build.Id }, new ServerMachineUse { MachineId = Prod.Id });
        var changes = 0;
        page.Changed += (_, _) => changes++;
        page.Machines[0].ServicesText = "not a|name";

        // The settings are stored as a whole; half of them being wrong must not reach the widget.
        page.Machines[1].IsPaused = true;
        Assert.Equal(0, changes);

        // Taking the one that is wrong off the widget makes the rest storable again.
        page.RemoveMachineCommand.Execute(page.Machines[0]);
        Assert.Equal(1, changes);
        Assert.Equal(Prod.Id, Assert.Single(page.ToSettings().Machines).MachineId);
        Assert.Equal([Build], page.AvailableMachines);
    }

    [Fact]
    public async Task CheckingAMachine_TellsWhatWasFoundOnIt()
    {
        var page = CreatePage(new ServerMachineUse { MachineId = Build.Id, Services = ["docker", "nginx"] });
        var build = page.Machines[0];
        Assert.True(build.CanCheck);

        await build.CheckCommand.ExecuteAsync(null);
        Assert.Equal(("Connected (Ubuntu 24.04.5 LTS).", false), (build.CheckResult, build.IsCheckFailed));

        // A mistyped service shows here, before it is missed on the page.
        _probe.Enqueue("build.example.org", FakeServerProbe.Snapshot(services: [new ServiceState("docker", "active"), new ServiceState("nginx", "unknown")]));
        await build.CheckCommand.ExecuteAsync(null);
        Assert.Equal("Connected (Ubuntu 24.04.5 LTS). Not active: nginx.", build.CheckResult);

        _probe.Enqueue("build.example.org", new IOException("Connection refused"));
        await build.CheckCommand.ExecuteAsync(null);
        Assert.Equal(("Connection refused", true), (build.CheckResult, build.IsCheckFailed));

        // The check never accepts a host key on its own: that is for the user to do, on the page.
        Assert.All(_probe.Calls, call => Assert.Equal("probe build.example.org Strict", call));
    }

    [Fact]
    public async Task WithoutAWayToReachMachines_NoCheckIsOffered()
    {
        var page = new ServerSettingsPageViewModel(
            new ServerWidgetSettings { Machines = [new ServerMachineUse { MachineId = Build.Id }] }, [Build]);
        var build = page.Machines[0];

        Assert.False(build.CanCheck);
        await build.CheckCommand.ExecuteAsync(null);
        Assert.Equal(string.Empty, build.CheckResult);
    }

    [Fact]
    public void TheRefreshRate_IsAnOptionAmongWhatFewChange()
    {
        var store = new InMemoryWidgetSettingsStore();
        var registry = new MachineRegistry(store, new InMemorySecretStore());
        var source = new ServerSettingsSource(store, registry);
        var page = new ServerSettingsPage(source, _probe, registry);
        var told = 0;
        page.Changed += (_, _) => told++;

        Assert.Equal("When Meerkat warns you about full disks and failed services.", page.Description);
        var refresh = Assert.IsType<WidgetChoiceOption>(Assert.Single(page.Options));
        Assert.Equal(("Refresh", true), (refresh.Title, refresh.IsAdvanced));
        Assert.Equal(["Fast", "Normal", "Economy"], refresh.Choices.Select(choice => choice.Title));
        Assert.Equal(("Normal", "Normal"), (refresh.Get(), refresh.Default));

        refresh.Set("Economical");

        Assert.Equal(RefreshRate.Economical, source.Current.Refresh);
        Assert.Equal("Economical", refresh.Get());
        Assert.Equal(1, told);

        // Opened again, the settings show what is stored by then.
        Assert.Equal("Economical", Assert.IsType<WidgetChoiceOption>(Assert.Single(page.Options)).Get());
    }

    [Fact]
    public void WhatThePageDoesNotShow_SurvivesAChangeMadeOnIt()
    {
        var settings = new ServerWidgetSettings
        {
            CustomIntervalSeconds = 45,
            Machines = [new ServerMachineUse { MachineId = Build.Id, IntervalSeconds = 90, Services = ["docker"] }],
        };
        var page = new ServerSettingsPageViewModel(settings, [Build, Prod], _probe);

        page.Machines[0].ServicesText = "docker, nginx";

        var stored = page.ToSettings();
        Assert.Equal(45, stored.CustomIntervalSeconds);
        Assert.Equal(90, Assert.Single(stored.Machines).IntervalSeconds);
    }

    [Fact]
    public void AMachineRemovedFromTheSharedList_IsGoneHereWhileTheRestStaysAsEntered()
    {
        var page = CreatePage(new ServerMachineUse { MachineId = Build.Id }, new ServerMachineUse { MachineId = Prod.Id });
        page.Machines[1].ServicesText = "nginx";
        page.Machines[1].IsOpen = true;
        page.IsPickerOpen = true;

        page.SetMachines([Prod]);

        var prod = Assert.Single(page.Machines);
        Assert.Equal(("prod.example.org", "nginx", true), (prod.Name, prod.ServicesText, prod.IsOpen));
        Assert.False(page.CanAddMachine);
        Assert.Equal("Every machine is listed already. Enter more on the Machines page.", page.AddMachineHint);

        // Adding one that is there already changes nothing, however the request came about.
        var changes = 0;
        page.Changed += (_, _) => changes++;
        page.AddMachineCommand.Execute(Prod);
        Assert.Single(page.Machines);
        Assert.Equal(0, changes);
        Assert.False(page.IsPickerOpen);
    }

    private ServerSettingsPageViewModel CreatePage(params ServerMachineUse[] uses) =>
        new(new ServerWidgetSettings { Machines = [.. uses] }, [Build, Prod], _probe);
}

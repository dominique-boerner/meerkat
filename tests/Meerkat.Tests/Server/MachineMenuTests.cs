using System.IO;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;
using Meerkat.Widgets.Server;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Server.ViewModels;

namespace Meerkat.Tests.Server;

/// <summary>The menu on the card of a machine: what it lists, and what choosing an entry does.</summary>
public sealed class MachineMenuTests
{
    private readonly FakeServerProbe _probe = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly FakeOverlayState _overlayState = new();
    private readonly FakeOverlayCommands _overlayCommands = new();
    private readonly FakeMachineActions _plugins = new();
    private readonly FiringTimeProvider _time = new();
    private readonly MachineRegistry _machines;

    public MachineMenuTests() => _machines = new MachineRegistry(_settingsStore, new InMemorySecretStore());

    [Fact]
    public async Task TheMenu_ListsWhatMeerkatOffers_ThenEachPlugin_AndRemovingLast()
    {
        _plugins.Add("Acme.Wake", new MachineAction { Id = "wake", Label = "Wake up", Run = Done });
        _plugins.Add("Acme.Services", new MachineAction { Id = "restart", Label = "Restart service …", Chooser = Chooser("nginx"), Run = Done });
        _plugins.Add("Acme.Services", new MachineAction { Id = "reboot", Label = "Reboot …", Confirm = (_, _) => new("Reboot?", "Everyone is thrown out.", "Reboot"), Run = Done });
        var viewModel = Start("nas");

        var groups = viewModel.MenuFor(viewModel.Hosts[0]);

        Assert.Equal([null, "Acme.Wake", "Acme.Services", null], groups.Select(group => group.Title));
        Assert.Equal(["Check now", "Open terminal", "Edit machine …"], groups[0].Items.Select(item => item.Title));
        Assert.Equal([("Restart service …", "choose"), ("Reboot …", "asks first")], groups[2].Items.Select(item => (item.Title, item.Hint)));
        var remove = Assert.Single(groups[3].Items);
        Assert.Equal(("Remove machine …", true, null), (remove.Title, remove.IsDanger, remove.Hint));

        // No line above the first group; every other one is set apart.
        Assert.Equal([false, true, true, true], groups.Select(group => group.HasLine));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionThatDoesNotApply_IsNotListed()
    {
        _plugins.Add("Acme.Wake", new MachineAction { Id = "wake", Label = "Wake up", AppliesTo = machine => machine.Name == "other", Run = Done });
        var viewModel = Start("nas");

        Assert.DoesNotContain(viewModel.MenuFor(viewModel.Hosts[0]), group => group.Title == "Acme.Wake");
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AnEntry_Runs_AndTheMenuSaysHowItEnded()
    {
        var running = new TaskCompletionSource<WidgetActionResult>();
        WidgetMachine? ranOn = null;
        _plugins.Add("Acme.Wake", new MachineAction
        {
            Id = "wake",
            Label = "Wake up",
            RunningText = (machine, _) => $"Waking {machine.Name} …",
            Run = (machine, _, _) =>
            {
                ranOn = machine;
                return running.Task;
            },
        });
        var viewModel = Start("nas");
        var menu = Open(viewModel);

        var choosing = menu.ChooseCommand.ExecuteAsync(Entry(menu, "Wake up"));

        Assert.Equal((MachineMenuStage.Running, "Waking nas …", "Wake up"), (menu.Stage, menu.RunningText, menu.Title));
        Assert.Equal("nas", ranOn?.Name);

        running.SetResult(WidgetActionResult.Success("Magic packet sent", "to 00:11:22:33:44:55"));
        await choosing;

        Assert.Equal((MachineMenuStage.Result, "Magic packet sent", "to 00:11:22:33:44:55", false), (menu.Stage, menu.ResultMessage, menu.ResultDetail, menu.IsFailure));
        Assert.True(menu.IsOpen);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task GoodNews_GoesOnItsOwn_AndAFailureStays()
    {
        var result = WidgetActionResult.Success("Done");
        _plugins.Add("Acme.Wake", new MachineAction { Id = "wake", Label = "Wake up", Run = (_, _, _) => Task.FromResult(result) });
        var viewModel = Start("nas");
        var menu = Open(viewModel);

        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Wake up"));
        Assert.Equal(MachineMenuStage.Result, menu.Stage);
        _time.Fire();

        Assert.Equal((MachineMenuStage.Menu, false), (menu.Stage, menu.IsOpen));

        result = WidgetActionResult.Failure("No answer", "timeout");
        menu = Open(viewModel);
        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Wake up"));
        _time.Fire();

        Assert.Equal((MachineMenuStage.Result, true, true), (menu.Stage, menu.IsFailure, menu.IsOpen));

        // Closed by a click elsewhere, the card keeps saying what went wrong.
        menu.IsOpen = false;
        Assert.Equal((true, "No answer"), (menu.ShowsCardLine, menu.CardLine));

        // Trying again runs it once more, without asking anything again.
        result = WidgetActionResult.Done;
        menu.ShowCommand.Execute(null);
        await menu.RetryCommand.ExecuteAsync(null);

        Assert.Equal((MachineMenuStage.Menu, false, false), (menu.Stage, menu.IsOpen, menu.ShowsCardLine));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionThatAsks_RunsOnlyOnceTheUserSaidSo()
    {
        var runs = 0;
        _plugins.Add("Acme.Services", new MachineAction
        {
            Id = "reboot",
            Label = "Reboot …",
            Confirm = (machine, _) => new($"Reboot {machine.Name}?", "Everyone is thrown out.", "Reboot"),
            Run = (_, _, _) =>
            {
                runs++;
                return Task.FromResult(WidgetActionResult.Done);
            },
        });
        var viewModel = Start("nas");
        var menu = Open(viewModel);

        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Reboot …"));

        Assert.Equal((MachineMenuStage.Confirm, "Reboot nas?", "Everyone is thrown out.", "Reboot"), (menu.Stage, menu.Question, menu.Detail, menu.ConfirmText));
        Assert.True(menu.CanGoBack);
        Assert.Equal(0, runs);

        menu.BackCommand.Execute(null);
        Assert.Equal((MachineMenuStage.Menu, true, 0), (menu.Stage, menu.IsOpen, runs));

        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Reboot …"));
        await menu.ConfirmCommand.ExecuteAsync(null);

        // It had nothing to say, so the menu closes.
        Assert.Equal((1, MachineMenuStage.Menu, false), (runs, menu.Stage, menu.IsOpen));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AQuestion_IsNotKept_WhenTheMenuIsClosedByAClickElsewhere()
    {
        _plugins.Add("Acme.Services", new MachineAction { Id = "reboot", Label = "Reboot …", Confirm = (_, _) => new("Reboot?", "Sure?", "Reboot"), Run = Done });
        var viewModel = Start("nas");
        var menu = Open(viewModel);
        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Reboot …"));

        menu.IsOpen = false;

        Assert.Equal((MachineMenuStage.Menu, false), (menu.Stage, menu.ShowsCardLine));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionWithAChooser_LoadsTheChoices_AndRunsWithTheChosenOne()
    {
        var loading = new TaskCompletionSource<WidgetMachineChoices>();
        WidgetMachineChoice? ranWith = null;
        _plugins.Add("Acme.Services", new MachineAction
        {
            Id = "restart",
            Label = "Restart service …",
            Chooser = new MachineChooser { LoadingText = "Looking for services …", ChooseText = "Restart", Load = (_, _) => loading.Task },
            Confirm = (_, choice) => new($"Restart {choice!.Title}?", "It is down for a moment.", "Restart"),
            Run = (_, choice, _) =>
            {
                ranWith = choice;
                return Task.FromResult(WidgetActionResult.Success($"{choice!.Title} restarted"));
            },
        });
        var viewModel = Start("nas");
        var menu = Open(viewModel);

        var choosing = menu.ChooseCommand.ExecuteAsync(Entry(menu, "Restart service …"));

        Assert.Equal((MachineMenuStage.Pick, true, "Looking for services …"), (menu.Stage, menu.IsLoading, menu.PickText));

        string[] names = ["nginx", "postgres", "redis", "sshd", "cron", "docker", "nginx-exporter"];
        loading.SetResult(new WidgetMachineChoices("7 services", [.. names.Select(name => new WidgetMachineChoice(name, name, "active"))]));
        await choosing;

        Assert.Equal((false, "7 services", true), (menu.IsLoading, menu.PickText, menu.ShowsFilter));
        Assert.All(menu.VisibleChoices, choice => Assert.Equal("Restart", choice.ChooseText));
        Assert.Equal(names, menu.VisibleChoices.Select(choice => choice.Title));

        menu.Filter = "NGI";
        Assert.Equal(["nginx", "nginx-exporter"], menu.VisibleChoices.Select(choice => choice.Title));

        await menu.PickCommand.ExecuteAsync(menu.VisibleChoices[0].Choice);
        Assert.Equal((MachineMenuStage.Confirm, "Restart nginx?"), (menu.Stage, menu.Question));

        await menu.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("nginx", ranWith?.Id);
        Assert.Equal((MachineMenuStage.Result, "nginx restarted"), (menu.Stage, menu.ResultMessage));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task FewChoices_NeedNoFilter_AndChoicesThatCannotBeLoadedEndAsAFailure()
    {
        var fails = false;
        _plugins.Add("Acme.Services", new MachineAction
        {
            Id = "restart",
            Label = "Restart service …",
            Chooser = new MachineChooser
            {
                LoadingText = "Looking …",
                ChooseText = "Restart",
                Load = (_, _) => fails
                    ? Task.FromException<WidgetMachineChoices>(new IOException("Connection refused"))
                    : Task.FromResult(new WidgetMachineChoices("1 service", [new WidgetMachineChoice("nginx", "nginx")])),
            },
            Run = Done,
        });
        var viewModel = Start("nas");
        var menu = Open(viewModel);

        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Restart service …"));
        Assert.False(menu.ShowsFilter);

        menu.BackCommand.Execute(null);
        fails = true;
        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Restart service …"));

        Assert.Equal((MachineMenuStage.Result, true, "Connection refused"), (menu.Stage, menu.IsFailure, menu.ResultDetail));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task WhatMeerkatOffers_Works()
    {
        var viewModel = Start("nas");
        var menu = Open(viewModel);

        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Open terminal"));
        Assert.Contains("terminal nas", _probe.Calls);
        Assert.False(menu.IsOpen);

        menu = Open(viewModel);
        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Edit machine …"));
        Assert.Equal(1, _overlayCommands.OpenMachinesCalls);

        _probe.Enqueue("nas", FakeServerProbe.Snapshot());
        menu = Open(viewModel);
        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Check now"));
        Assert.True(viewModel.Hosts[0].IsOnline);

        _probe.TerminalFailure = new IOException("No terminal program found");
        menu = Open(viewModel);
        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Open terminal"));
        Assert.Equal((MachineMenuStage.Result, true, "No terminal program found"), (menu.Stage, menu.IsFailure, menu.ResultDetail));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task APausedMachine_IsNotOfferedToBeChecked()
    {
        var viewModel = Start("nas");
        viewModel.PauseHostCommand.Execute(viewModel.Hosts[0]);

        Assert.DoesNotContain(viewModel.MenuFor(viewModel.Hosts[0])[0].Items, item => item.Title == "Check now");
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task RemovingAMachine_AsksFirst_AndTakesItFromTheSharedList()
    {
        var viewModel = Start("nas", "db");
        var nas = viewModel.Hosts.Single(host => host.Name == "nas");
        viewModel.OpenMenuCommand.Execute(nas);
        var menu = nas.Menu;

        await menu.ChooseCommand.ExecuteAsync(Entry(menu, "Remove machine …"));

        Assert.Equal((MachineMenuStage.Confirm, "Remove nas?", "Remove", true), (menu.Stage, menu.Question, menu.ConfirmText, menu.IsDanger));
        Assert.Contains("Docker", menu.Detail, StringComparison.Ordinal);
        Assert.Equal(2, _machines.Machines.Count);

        await menu.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["db"], _machines.Machines.Select(machine => machine.Name));

        // The widget ends what watches the machines before it loads them anew.
        for (var waited = 0; viewModel.Hosts.Count != 1 && waited < 200; waited++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(["db"], viewModel.Hosts.Select(host => host.Name));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AMachineThatDoesNotAnswer_ShowsWhatMayBringItBack_OnItsCard()
    {
        var woken = 0;
        _plugins.Add("Acme.Wake", new MachineAction
        {
            Id = "wake",
            Label = "Wake up",
            ShowOnOfflineCard = true,
            Run = (_, _, _) =>
            {
                woken++;
                return Task.FromResult(WidgetActionResult.Success("Magic packet sent"));
            },
        });
        _plugins.Add("Acme.Wake", new MachineAction { Id = "other", Label = "Something else", Run = Done });
        var viewModel = Start("nas");
        var host = viewModel.Hosts[0];
        Assert.Empty(host.OfflineActions);

        _probe.Enqueue("nas", new IOException("Connection timed out"));
        await viewModel.CheckAsync(host, CancellationToken.None);

        var wake = Assert.Single(host.OfflineActions);
        Assert.Equal("Wake up", wake.Title);

        // It asks nothing, so the menu stays closed and the card says how it went.
        await host.Menu.StartCommand.ExecuteAsync(wake);

        Assert.Equal((1, false, true, "Magic packet sent"), (woken, host.Menu.IsOpen, host.Menu.ShowsCardLine, host.Menu.CardLine));

        _probe.Enqueue("nas", FakeServerProbe.Snapshot());
        await viewModel.CheckAsync(host, CancellationToken.None);

        Assert.Empty(host.OfflineActions);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task WhatAPluginAddsLater_ReachesTheCard()
    {
        var viewModel = Start("nas");
        var host = viewModel.Hosts[0];
        _probe.Enqueue("nas", new IOException("Connection timed out"));
        await viewModel.CheckAsync(host, CancellationToken.None);

        _plugins.Add("Acme.Wake", new MachineAction { Id = "wake", Label = "Wake up", ShowOnOfflineCard = true, Run = Done });

        Assert.Single(host.OfflineActions);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionForTheSearch_IsOfferedWithTheMachinesItAppliesTo_AndSaysHowItEnded()
    {
        _plugins.Add("Acme.Wake", new MachineAction
        {
            Id = "wake",
            Label = "Wake up",
            SearchLabel = "Wake a server",
            AppliesTo = machine => machine.Name != "db",
            Run = (machine, _, _) => Task.FromResult(WidgetActionResult.Success($"Woke {machine.Name}")),
        });
        _plugins.Add("Acme.Wake", new MachineAction { Id = "quiet", Label = "Not for the search", Run = Done });
        var viewModel = Start("nas", "db", "build");

        var action = Assert.Single(viewModel.Actions, action => action.Id.StartsWith("machine:", StringComparison.Ordinal));

        Assert.Equal(("machine:Acme.Wake:wake", "Wake a server"), (action.Id, action.Title));
        var targets = Assert.Single(action.Targets!()).Targets;
        Assert.Equal(["build", "nas"], targets.Select(target => target.Title).Order());

        var result = await action.Run(targets.Single(target => target.Title == "nas"), CancellationToken.None);

        Assert.Equal((true, "Woke nas"), (result.Succeeded, result.Message));
        Assert.Empty(_overlayCommands.ShownWidgets);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionFromTheSearchThatAsks_AsksOnTheCardOfTheMachine()
    {
        var runs = 0;
        _plugins.Add("Acme.Services", new MachineAction
        {
            Id = "reboot",
            Label = "Reboot …",
            SearchLabel = "Reboot a server",
            Confirm = (machine, _) => new($"Reboot {machine.Name}?", "Everyone is thrown out.", "Reboot"),
            Run = (_, _, _) =>
            {
                runs++;
                return Task.FromResult(WidgetActionResult.Done);
            },
        });
        var viewModel = Start("nas");
        var action = viewModel.Actions.Single(action => action.Title == "Reboot a server");

        var result = await action.Run(Assert.Single(action.Targets!()).Targets[0], CancellationToken.None);

        var menu = viewModel.Hosts[0].Menu;
        Assert.True(result.Succeeded);
        Assert.Equal([ServerWidget.WidgetId], _overlayCommands.ShownWidgets);
        Assert.Equal((MachineMenuStage.Confirm, true, "Reboot nas?", 0), (menu.Stage, menu.IsOpen, menu.Question, runs));

        // There is no list behind the question, so there is nothing to go back to.
        Assert.False(menu.CanGoBack);

        await menu.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal(1, runs);
        await viewModel.StopAsync();
    }

    private static Task<WidgetActionResult> Done(WidgetMachine machine, WidgetMachineChoice? choice, CancellationToken cancellationToken) =>
        Task.FromResult(WidgetActionResult.Done);

    private static MachineChooser Chooser(params string[] choices) => new()
    {
        LoadingText = "Loading …",
        ChooseText = "Choose",
        Load = (_, _) => Task.FromResult(new WidgetMachineChoices("Choose one", [.. choices.Select(choice => new WidgetMachineChoice(choice, choice))])),
    };

    private static MachineMenuViewModel Open(ServerWidgetViewModel viewModel)
    {
        viewModel.OpenMenuCommand.Execute(viewModel.Hosts[0]);
        Assert.True(viewModel.Hosts[0].Menu.IsOpen);
        return viewModel.Hosts[0].Menu;
    }

    private static MachineMenuItem Entry(MachineMenuViewModel menu, string title) =>
        menu.Groups.SelectMany(group => group.Items).Single(item => item.Title == title);

    private ServerWidgetViewModel Start(params string[] names)
    {
        foreach (var name in names)
        {
            _machines.Save(new SshMachine { Id = name, Name = name, Address = name });
        }

        _settingsStore.Save(ServerWidget.WidgetId, new ServerWidgetSettings { Machines = [.. names.Select(name => new ServerMachineUse { MachineId = name })] });

        // The overlay stays hidden, so nothing is checked on its own and the test decides when a server is asked.
        var viewModel = new ServerWidgetViewModel(
            _probe, new ServerSettingsSource(_settingsStore, _machines), _overlayState, _overlayCommands, _time, _machines, _plugins);
        viewModel.Start();
        return viewModel;
    }

    /// <summary>What plugins added for machines, handed out the way Meerkat does: bound to the machine asked about.</summary>
    private sealed class FakeMachineActions : IMeerkatMachines, IMachineActions
    {
        private readonly List<(string Owner, MachineAction Action)> _added = [];

        public event EventHandler? Changed;

        public IMachineActions Actions => this;

        public IDisposable Add(MachineAction action) => throw new NotSupportedException("Say whose action it is.");

        public void Add(string owner, MachineAction action)
        {
            _added.Add((owner, action));
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public IReadOnlyList<WidgetMachineActionOffer> ActionsFor(WidgetMachine machine) =>
        [
            .. _added
                .Where(added => added.Action.AppliesTo?.Invoke(machine) ?? true)
                .Select(added => new WidgetMachineActionOffer(added.Owner, new WidgetMachineAction
                {
                    Id = added.Action.Id,
                    Title = added.Action.Label,
                    ShowOnOfflineCard = added.Action.ShowOnOfflineCard,
                    SearchTitle = added.Action.SearchLabel,
                    Chooser = added.Action.Chooser is { } chooser
                        ? new WidgetMachineChooser { LoadingText = chooser.LoadingText, ChooseText = chooser.ChooseText, Load = cancellationToken => chooser.Load(machine, cancellationToken) }
                        : null,
                    Confirm = added.Action.Confirm is { } confirm ? choice => confirm(machine, choice) : null,
                    RunningText = added.Action.RunningText is { } runningText ? choice => runningText(machine, choice) : null,
                    Run = (choice, cancellationToken) => added.Action.Run(machine, choice, cancellationToken),
                })),
        ];
    }

    /// <summary>A clock whose timers fire when the test says so, and at once: what waits for time to pass goes on.</summary>
    private sealed class FiringTimeProvider : TimeProvider
    {
        private readonly List<Pending> _timers = [];

        public void Fire()
        {
            foreach (var timer in _timers.ToList())
            {
                timer.Fire();
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Pending(this, callback, state);
            _timers.Add(timer);
            return timer;
        }

        private sealed class Pending(FiringTimeProvider owner, TimerCallback callback, object? state) : ITimer
        {
            public void Fire()
            {
                owner._timers.Remove(this);
                callback(state);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => owner._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}

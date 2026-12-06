using System.IO;
using Avalonia.Controls;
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

    [Fact]
    public async Task AnActionAPluginAdded_IsOfferedForTheMachinesItAppliesTo_WithTheMachineItWasListedFor()
    {
        var apps = new MeerkatApps(new WidgetReports(new ErrorLog(_log)), new ErrorLog(_log), _actions);
        var plugin = apps.For("Acme.Wake");
        var ran = new List<string>();
        var told = 0;
        plugin.Machines.Changed += (_, _) => told++;

        plugin.Machines.Actions.Add(new MachineAction
        {
            Id = "wake",
            Label = "Wake up",
            SearchLabel = "Wake a machine",
            ShowOnOfflineCard = true,
            AppliesTo = machine => !machine.IsOnline,
            Confirm = (machine, _) => new WidgetActionConfirmation($"Wake {machine.Name}?", "It takes a minute.", "Wake"),
            RunningText = (machine, _) => $"Waking {machine.Name} …",
            Chooser = new MachineChooser
            {
                LoadingText = "Looking …",
                ChooseText = "Wake",
                Load = (machine, _) => Task.FromResult(new WidgetMachineChoices($"Ports of {machine.Name}", [new WidgetMachineChoice("1", "First")])),
            },
            Run = (machine, choice, _) =>
            {
                ran.Add($"{machine.Id}/{choice?.Id}");
                return Task.FromResult(WidgetActionResult.Success("Sent."));
            },
        });

        // Adding it tells whoever shows machines, and the settings say whose it is.
        Assert.Equal(1, told);
        Assert.Equal(["\"Wake up\" on machines"], apps.Describe("Acme.Wake"));
        Assert.Empty(apps.Describe("Somebody.Else"));

        // Not for the machine that answers.
        Assert.Empty(plugin.Machines.ActionsFor(Machine));

        var off = new WidgetMachine("attic", "Attic", false);
        var offer = Assert.Single(plugin.Machines.ActionsFor(off));
        var action = offer.Action;
        Assert.Equal(("Acme.Wake", "wake", "Wake up", "Wake a machine", true), (offer.WidgetId, action.Id, action.Title, action.SearchTitle, action.ShowOnOfflineCard));
        Assert.Equal("Wake Attic?", action.Confirm!(null)!.Question);
        Assert.Equal("Waking Attic …", action.RunningText!(null));
        Assert.Equal(("Looking …", "Wake"), (action.Chooser!.LoadingText, action.Chooser.ChooseText));
        var choices = await action.Chooser.Load(CancellationToken.None);
        Assert.Equal("Ports of Attic", choices.Text);

        var result = await action.Run(choices.Choices[0], CancellationToken.None);

        Assert.Equal((true, "Sent."), (result.Succeeded, result.Message));
        Assert.Equal(["attic/1"], ran);
    }

    [Fact]
    public void WhatPluginsAdded_ComesAfterWhatWidgetsOffer_AndEveryAppAnswersTheSame()
    {
        var apps = new MeerkatApps(new WidgetReports(new ErrorLog(_log)), new ErrorLog(_log), _actions);
        _actions.Attach(() => [new Offering("demo", fails: false)]);
        apps.For("Acme.Wake").Machines.Actions.Add(Added("wake", "Wake up"));

        var offers = apps.For("Somebody.Else").Machines.ActionsFor(Machine);

        Assert.Equal([("demo", "restart"), ("Acme.Wake", "wake")], offers.Select(offer => (offer.WidgetId, offer.Action.Id)));

        // The service of the contracts 2.0 answers the same.
        Assert.Equal(offers.Select(offer => offer.Action.Id), _actions.For(Machine).Select(offer => offer.Action.Id));
    }

    [Fact]
    public void AddingTheSameIdAgain_ReplacesTheEarlierOne_AndWhatWasAddedCanBeTakenBack()
    {
        var plugin = new MeerkatApps(new WidgetReports(new ErrorLog(_log)), new ErrorLog(_log), _actions).For("Acme.Wake");
        var other = new MeerkatApps(new WidgetReports(new ErrorLog(_log)), new ErrorLog(_log), _actions).For("Acme.Other");
        plugin.Machines.Actions.Add(Added("wake", "Wake up"));
        var second = plugin.Machines.Actions.Add(Added("wake", "Wake"));

        // Another plugin may pick the same id; whose it is tells them apart.
        other.Machines.Actions.Add(Added("wake", "Wake too"));
        Assert.Equal([("Acme.Wake", "Wake"), ("Acme.Other", "Wake too")], _actions.For(Machine).Select(offer => (offer.WidgetId, offer.Action.Title)));

        var told = 0;
        _actions.Changed += (_, _) => told++;
        second.Dispose();
        second.Dispose();

        Assert.Equal("Wake too", Assert.Single(_actions.For(Machine)).Action.Title);
        Assert.Equal(1, told);
    }

    [Fact]
    public async Task AnActionThatThrows_IsANo_OrAFailure_AndIsWrittenDown()
    {
        var plugin = new MeerkatApps(new WidgetReports(new ErrorLog(_log)), new ErrorLog(_log), _actions).For("Acme.Wake");
        plugin.Machines.Actions.Add(new MachineAction
        {
            Id = "asks",
            Label = "Asks badly",
            AppliesTo = _ => throw new InvalidOperationException("cannot say"),
            Run = (_, _, _) => Task.FromResult(WidgetActionResult.Done),
        });
        plugin.Machines.Actions.Add(new MachineAction
        {
            Id = "runs",
            Label = "Runs badly",
            Run = (_, _, _) => throw new InvalidOperationException("no route"),
        });

        var action = Assert.Single(_actions.For(Machine)).Action;
        var result = await action.Run(null, CancellationToken.None);

        Assert.Equal((false, "Runs badly failed", "no route"), (result.Succeeded, result.Message, result.Detail));
        var log = File.ReadAllText(_log);
        Assert.Contains("'asks' of 'Acme.Wake'", log, StringComparison.Ordinal);
        Assert.Contains("'runs' of 'Acme.Wake'", log, StringComparison.Ordinal);
    }

    private static MachineAction Added(string id, string label) => new()
    {
        Id = id,
        Label = label,
        Run = (_, _, _) => Task.FromResult(WidgetActionResult.Done),
    };

    private sealed class Silent : IOverlayWidget
    {
        public string Id => "silent";

        public string Title => "Silent";

        public Control View => throw new NotSupportedException();

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Offering(string id, bool fails) : IOverlayWidget
    {
        public string Id => id;

        public string Title => id;

        public Control View => throw new NotSupportedException();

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

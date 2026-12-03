using Meerkat.Abstractions;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Server.ViewModels;

namespace Meerkat.Tests.Server;

/// <summary>What other widgets offer for a machine, as the Server widget shows and runs it.</summary>
public class ServerMachineActionTests
{
    private readonly FakeMachineActions _offered = new();
    private readonly FakeOverlayCommands _commands = new();
    private readonly List<string> _ran = [];

    [Fact]
    public async Task Entry_IsInTheMenuBeforeTheOwnEntries_WhileItIsOffered()
    {
        var viewModel = Start();
        var host = viewModel.Hosts[0];
        Assert.Equal(["Sync"], host.Menu.Select(entry => entry.Title));
        Assert.True(host.HasMenu);

        _offered.Offer(Action("Restart service"));

        Assert.Equal(["Restart service", "Sync"], host.Menu.Select(entry => entry.Title));

        _offered.Withdraw();

        Assert.Equal(["Sync"], host.Menu.Select(entry => entry.Title));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task Widgets_AreAskedWithTheStateOfTheMachine()
    {
        _offered.OnlyOnline = true;
        _offered.Offer(Action("Restart service"));
        var viewModel = Start();
        var host = viewModel.Hosts[0];
        Assert.Equal(new WidgetMachine("nas", "My NAS", false), _offered.Asked[^1]);
        Assert.DoesNotContain(host.Menu, entry => entry.Title == "Restart service");

        await viewModel.CheckAsync(host, CancellationToken.None);

        Assert.Equal(new WidgetMachine("nas", "My NAS", true), _offered.Asked[^1]);
        Assert.Contains(host.Menu, entry => entry.Title == "Restart service");
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionForMachinesThatAreOff_IsAButtonOnTheirCardAndComesFirst()
    {
        _offered.Offer(
            Action("Restart service", searchTitle: "Restart service on a server"),
            Action("Switch on", id: "on", searchTitle: "Switch a server on", onOfflineCard: true));
        var probe = new FakeServerProbe();
        var viewModel = Start(probe);
        var host = viewModel.Hosts[0];

        // Not checked yet: nobody knows whether the machine is off.
        Assert.False(host.ShowsOfflineActions);
        Assert.Equal(["Switch on", "Restart service"], host.Menu.Select(entry => entry.Title).Where(title => title is "Switch on" or "Restart service"));
        Assert.Equal(
            ["Switch a server on", "Restart service on a server"],
            viewModel.Actions.Select(action => action.Title).Where(title => title is "Switch a server on" or "Restart service on a server"));

        probe.Enqueue("nas", new ProbeException(ProbeFailureKind.Unreachable, "SSH timeout"));
        await viewModel.CheckAsync(host, CancellationToken.None);

        Assert.True(host.ShowsOfflineActions);
        var button = Assert.Single(host.OfflineActions);
        Assert.Equal("Switch on", button.Title);
        button.Command.Execute(null);
        Assert.Equal("Done", Assert.Single(host.Notices).Text);

        await viewModel.CheckAsync(host, CancellationToken.None);

        // It answers again.
        Assert.False(host.ShowsOfflineActions);
        var search = viewModel.Actions.Single(action => action.Title == "Switch a server on");
        Assert.Equal("online", Assert.Single(Assert.Single(search.Targets!()).Targets).Hint);

        _offered.Withdraw();
        Assert.Empty(host.OfflineActions);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionWithoutAQuestion_RunsAtOnceAndSaysHowItWent()
    {
        var running = new TaskCompletionSource<WidgetActionResult>();
        _offered.Offer(Action("Restart service", run: _ => running.Task, runningText: _ => "Restarting the service …"));
        var viewModel = Start();
        var host = viewModel.Hosts[0];

        host.Menu[0].Command.Execute(null);

        var notice = Assert.Single(host.Notices);
        Assert.Equal("Restarting the service …", notice.Text);
        Assert.True(notice.IsRunning);
        Assert.Null(host.Prompt);

        running.SetResult(WidgetActionResult.Success("The service restarted"));
        await Task.Yield();

        notice = Assert.Single(host.Notices);
        Assert.Equal("The service restarted", notice.Text);
        Assert.False(notice.IsRunning);
        Assert.False(notice.IsFailure);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionThatAsks_RunsOnlyOnceConfirmed_AndAFailureStaysWithItsDetail()
    {
        _offered.Offer(Action(
            "Restart service …",
            confirm: _ => new WidgetActionConfirmation("Restart it?", "Everyone is signed out.", "Restart"),
            run: _ => Task.FromResult(WidgetActionResult.Failure("It did not restart", "access denied"))));
        var viewModel = Start();
        var host = viewModel.Hosts[0];

        host.Menu[0].Command.Execute(null);
        Assert.Equal(("Restart it?", "Everyone is signed out.", "Restart"), (host.Prompt!.Question, host.Prompt.QuestionDetail, host.Prompt.ConfirmText));
        viewModel.CloseMachineActionCommand.Execute(host);
        Assert.Null(host.Prompt);
        Assert.Empty(_ran);

        host.Menu[0].Command.Execute(null);
        viewModel.ConfirmMachineActionCommand.Execute(host);

        Assert.Null(host.Prompt);
        Assert.Equal([""], _ran);
        var notice = Assert.Single(host.Notices);
        Assert.Equal(("It did not restart", "access denied", true), (notice.Text, notice.Details, notice.IsFailure));
        viewModel.ExpireNotices(DateTimeOffset.Now.AddHours(1));
        Assert.Single(host.Notices);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionWithChoices_LoadsThemThenAsksAboutTheChosenOne()
    {
        var loading = new TaskCompletionSource<WidgetMachineChoices>();
        var loads = 0;
        _offered.Offer(Action(
            "Switch to …",
            chooser: new WidgetMachineChooser
            {
                LoadingText = "Looking …",
                ChooseText = "Switch",
                Load = _ =>
                {
                    loads++;
                    return loading.Task;
                },
            },
            confirm: choice => new WidgetActionConfirmation($"Switch to {choice!.Title}?", "It takes a moment.", "Switch now")));
        var viewModel = Start();
        var host = viewModel.Hosts[0];
        Assert.Equal(0, loads);

        host.Menu[0].Command.Execute(null);
        Assert.Equal("Looking …", host.Prompt!.Text);

        loading.SetResult(new WidgetMachineChoices("Switch to:", [new("a", "Blue", "1"), new("b", "Green")]));
        await Task.Yield();

        Assert.Equal("Switch to:", host.Prompt.Text);
        Assert.Equal(["Blue", "Green"], host.Prompt.Choices.Select(choice => choice.Title));
        Assert.Equal("Switch", host.Prompt.Choices[0].ChooseText);

        viewModel.ChooseMachineChoiceCommand.Execute(host.Prompt.Choices[1]);
        Assert.Equal("Switch to Green?", host.Prompt.Question);
        Assert.Empty(_ran);

        viewModel.ConfirmMachineActionCommand.Execute(host);

        Assert.Equal(["b"], _ran);
        Assert.Null(host.Prompt);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task Prompt_ClosesWhenTheActionIsNoLongerOffered()
    {
        _offered.Offer(Action("Restart service …", confirm: _ => new WidgetActionConfirmation("Restart it?", "Now.", "Restart")));
        var viewModel = Start();
        var host = viewModel.Hosts[0];
        host.Menu[0].Command.Execute(null);

        _offered.Withdraw();

        Assert.Null(host.Prompt);
        viewModel.ConfirmMachineActionCommand.Execute(host);
        Assert.Empty(_ran);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task WhatThrows_IsShownWithTheMachine_AndAFailingQuestionRunsNothing()
    {
        _offered.Offer(
            Action("Question", id: "question", confirm: _ => throw new InvalidOperationException("no question")),
            Action("Run", id: "run", run: _ => throw new InvalidOperationException("no run")),
            Action("Choose …", id: "choose", chooser: new WidgetMachineChooser
            {
                LoadingText = "Looking …",
                ChooseText = "Take",
                Load = _ => throw new InvalidOperationException("no choices"),
            }));
        var viewModel = Start();
        var host = viewModel.Hosts[0];

        host.Menu.Single(entry => entry.Title == "Question").Command.Execute(null);
        Assert.Empty(_ran);
        Assert.Equal(("Question failed.", "no question"), (host.Notices[^1].Text, host.Notices[^1].Details));

        host.Menu.Single(entry => entry.Title == "Run").Command.Execute(null);
        Assert.Equal(("Run failed.", "no run", true), (host.Notices[^1].Text, host.Notices[^1].Details, host.Notices[^1].IsFailure));

        host.Menu.Single(entry => entry.Title == "Choose …").Command.Execute(null);
        Assert.Equal("Choose: the choices could not be loaded.", host.Prompt!.Text);
        Assert.Equal("no choices", host.Prompt.Details);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionSearch_OffersTheActionWithItsMachines_AndShowsTheCardForAChoice()
    {
        _offered.Offer(
            Action("Restart service …", id: "restart", searchTitle: "Restart service on a server", confirm: _ => new WidgetActionConfirmation("Restart it?", "Now.", "Restart")),
            Action("Switch to …", id: "switch", searchTitle: "Switch a server", chooser: new WidgetMachineChooser
            {
                LoadingText = "Looking …",
                ChooseText = "Switch",
                Load = _ => Task.FromResult(new WidgetMachineChoices("Switch to:", [new("a", "Blue")])),
            }),
            Action("Only in the menu", id: "menu"));
        var viewModel = Start();
        var host = viewModel.Hosts[0];

        var restart = viewModel.Actions.Single(action => action.Id == ServerWidgetViewModel.MachineActionId("demo", "restart"));
        var switching = viewModel.Actions.Single(action => action.Title == "Switch a server");
        Assert.DoesNotContain(viewModel.Actions, action => action.Title == "Only in the menu");
        var target = Assert.Single(Assert.Single(restart.Targets!()).Targets);
        Assert.Equal(("nas", "My NAS"), (target.Id, target.Title));

        // Asked by the search itself, so the card does not ask a second time.
        Assert.Equal("Restart it?", restart.Confirm!(target)!.Question);
        await restart.Run(target, CancellationToken.None);
        Assert.Equal([""], _ran);
        Assert.Null(host.Prompt);
        Assert.Empty(_commands.ShownWidgets);

        Assert.Null(switching.Confirm!(target));
        var result = await switching.Run(target, CancellationToken.None);

        Assert.Equal(WidgetActionResult.Done, result);
        Assert.Equal(["server"], _commands.ShownWidgets);
        Assert.Equal("Switch to:", host.Prompt!.Text);

        _offered.Withdraw();
        Assert.False((await restart.Run(target, CancellationToken.None)).Succeeded);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task StoppedWidget_NoLongerListens()
    {
        var viewModel = Start();
        await viewModel.StopAsync();

        Assert.False(_offered.HasListeners);
    }

    private WidgetMachineAction Action(
        string title,
        string id = "act",
        string? searchTitle = null,
        WidgetMachineChooser? chooser = null,
        Func<WidgetMachineChoice?, WidgetActionConfirmation?>? confirm = null,
        Func<WidgetMachineChoice?, Task<WidgetActionResult>>? run = null,
        Func<WidgetMachineChoice?, string>? runningText = null,
        bool onOfflineCard = false) => new()
    {
        Id = id,
        Title = title,
        ShowOnOfflineCard = onOfflineCard,
        SearchTitle = searchTitle,
        Chooser = chooser,
        Confirm = confirm,
        RunningText = runningText,
        Run = (choice, _) =>
        {
            _ran.Add(choice?.Id ?? string.Empty);
            return run?.Invoke(choice) ?? Task.FromResult(WidgetActionResult.Success("Done"));
        },
    };

    private ServerWidgetViewModel Start(FakeServerProbe? probe = null)
    {
        var source = new ServerSettingsSource(new InMemoryWidgetSettingsStore());
        source.Current.Hosts.Add(new ServerHost
        {
            Id = "nas",
            Name = "My NAS",
            Address = "nas",
            MenuEntries = [new() { Title = "Sync", Program = "sync-files" }],
        });

        // Hidden, so that nothing is checked unless a test does.
        var viewModel = new ServerWidgetViewModel(
            probe ?? new FakeServerProbe(), source, new FakeOverlayState(), _commands, TimeProvider.System, machineActions: _offered);
        viewModel.Start();
        return viewModel;
    }

    private sealed class FakeMachineActions : IWidgetMachineActions
    {
        private IReadOnlyList<WidgetMachineAction> _actions = [];

        public List<WidgetMachine> Asked { get; } = [];

        public bool OnlyOnline { get; set; }

        public bool HasListeners => Changed is not null;

        public event EventHandler? Changed;

        public void Offer(params WidgetMachineAction[] actions)
        {
            _actions = actions;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Withdraw() => Offer();

        public IReadOnlyList<WidgetMachineActionOffer> For(WidgetMachine machine)
        {
            Asked.Add(machine);
            return OnlyOnline && !machine.IsOnline ? [] : [.. _actions.Select(action => new WidgetMachineActionOffer("demo", action))];
        }
    }
}

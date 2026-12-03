using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Server.ViewModels;
using Meerkat.Widgets.Server.Views;

namespace Meerkat.Linux.Views.ServerServices.Tests;

public class ServerViewTests
{
    [Fact]
    public Task ClickingAHost_OpensAndClosesIt() => Headless.Run(async () =>
    {
        var (viewModel, window) = ShowWidget(isPaused: false);
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();

        var details = window.Classed<StackPanel>("details");
        var compact = window.Classed<StackPanel>("compact");
        var header = window.All<Button>().Single(button => button.Command == viewModel.ToggleExpandedCommand);
        Assert.False(details.IsVisible);
        Assert.True(compact.IsVisible);
        Assert.Equal("· 41 days", Detail(window));

        window.Click(header);

        Assert.True(details.IsVisible);
        Assert.False(compact.IsVisible);
        Assert.Equal("Ubuntu 24.04.5 LTS · up 41 days", Detail(window));
        Assert.False(window.Classed<StackPanel>("units").IsVisible);

        window.Click(header);

        Assert.False(details.IsVisible);
        Assert.Equal("· 41 days", Detail(window));
        await viewModel.StopAsync();
    });

    [Fact]
    public Task PausedHost_SaysSoAndCanBeResumed() => Headless.Run(async () =>
    {
        var (viewModel, window) = ShowWidget(isPaused: true);
        Assert.Equal("· paused", IdleText(window));
        var resume = window.ButtonWith("Resume");

        window.Click(resume);

        Assert.Equal(HostState.Pending, viewModel.Hosts[0].State);
        Assert.Equal("· checking …", IdleText(window));
        Assert.False(resume.IsVisible);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task MachineThatIsOff_IsShownGreyWithoutAFailureCard() => Headless.Run(async () =>
    {
        var probe = new FakeProbe { Failure = new ProbeException(ProbeFailureKind.Unreachable, "SSH timeout") { IsNoAnswer = true } };
        var (viewModel, window) = ShowWidget(new ServerMachineUse { MachineId = "build", MayBeOff = true }, probe);

        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();

        Assert.True(window.Classed<Border>("idle").IsVisible);
        Assert.False(window.Classed<Border>("failure").IsVisible);
        Assert.Equal("· off", IdleText(window));
        Assert.DoesNotContain(window.All<Button>(), button => button.Content as string == "Resume" && button.IsEffectivelyVisible);
        await viewModel.StopAsync();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RightClickingAMachine_OffersItsEntries(bool isPaused) => Headless.Run(async () =>
    {
        // Paused, or not answering: in both cases the card takes the click, also beside its texts.
        var probe = new FakeProbe { Failure = new ProbeException(ProbeFailureKind.Unreachable, "SSH timeout") };
        var use = new ServerMachineUse { MachineId = "build", IsPaused = isPaused, MenuEntries = [new() { Title = "Play", Program = "missing" }] };
        var (viewModel, window) = ShowWidget(use, probe);
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        var card = window.Classed<Border>("host");
        var menu = card.ContextMenu!;
        Assert.False(menu.IsOpen);

        var point = card.TranslatePoint(new Avalonia.Point(200, 4), window)!.Value;
        window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
        Headless.Settle();

        Assert.True(menu.IsOpen);
        var item = Assert.Single(menu.GetRealizedContainers().OfType<MenuItem>());
        Assert.Equal("Play", item.Header);

        item.Command!.Execute(null);
        menu.Close();
        Headless.Settle();

        Assert.Equal("Play could not be started.", window.Classed<TextBlock>("noticeText").Text);
        window.Click(window.All<Button>().Single(button => button.Command == viewModel.DismissNoticeCommand));
        Assert.DoesNotContain(window.All<Border>(), border => border.Classes.Contains("notice"));
        await viewModel.StopAsync();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task MachineThatDoesNotAnswer_HasAButtonForWhatItNeeds(bool mayBeOff) => Headless.Run(async () =>
    {
        var probe = new FakeProbe { Failure = new ProbeException(ProbeFailureKind.Unreachable, "SSH timeout") { IsNoAnswer = true } };
        var actions = new FakeOfflineActions();
        var (viewModel, window) = ShowWidget(new ServerMachineUse { MachineId = "build", MayBeOff = mayBeOff }, probe, machineActions: actions);
        Assert.Empty(OfflineButtons(window));

        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        var button = Assert.Single(OfflineButtons(window));
        Assert.Equal("Switch on", button.Content);
        window.Click(button);

        Assert.Equal(1, actions.Runs);

        // Awake again, there is nothing to switch on.
        probe.Failure = null;
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        Assert.Empty(OfflineButtons(window));
        await viewModel.StopAsync();
    });

    private static List<Button> OfflineButtons(Window window) =>
        [.. window.All<Button>().Where(button => button.Classes.Contains("offlineAction") && button.IsEffectivelyVisible)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MoreButton_OpensTheMenuOfTheCard(bool isOnline) => Headless.Run(async () =>
    {
        var probe = new FakeProbe { Failure = isOnline ? null : new ProbeException(ProbeFailureKind.AuthenticationFailed, "no") };
        var use = new ServerMachineUse { MachineId = "build", MenuEntries = [new() { Title = "Play", Program = "play" }] };
        var (viewModel, window) = ShowWidget(use, probe);
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        var menu = window.Classed<Border>("host").ContextMenu!;
        var more = window.All<Button>().Single(button => button.Classes.Contains("more") && button.IsEffectivelyVisible);

        window.Click(more);

        Assert.True(menu.IsOpen);
        Assert.Same(more, menu.PlacementTarget);
        Assert.Equal(["Play"], menu.GetRealizedContainers().OfType<MenuItem>().Select(item => item.Header));
        // The head of an online machine was not clicked along with the button.
        Assert.False(viewModel.Hosts[0].IsExpanded && isOnline);
        menu.Close();
        Headless.Settle();
        Assert.Null(menu.PlacementTarget);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task WithoutAnythingToChoose_ThereIsNoMoreButton() => Headless.Run(async () =>
    {
        var (viewModel, window) = ShowWidget(isPaused: false);
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();

        Assert.DoesNotContain(window.All<Button>(), button => button.Classes.Contains("more") && button.IsEffectivelyVisible);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task RightClickingAMachineWithoutEntries_OpensNoEmptyMenu() => Headless.Run(async () =>
    {
        var (viewModel, window) = ShowWidget(isPaused: false);
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        var card = window.Classed<Border>("host");
        var point = card.TranslatePoint(new Avalonia.Point(40, 10), window)!.Value;

        window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
        Headless.Settle();

        Assert.False(card.ContextMenu!.IsOpen);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task OwnMenuEntry_AsksInThePanelAndRunsItsProgram() => Headless.Run(async () =>
    {
        var launcher = new FakeLauncher();
        var use = new ServerMachineUse
        {
            MachineId = "build",
            MenuEntries = [new() { Title = "Reboot", Program = "~/bin/reboot-it", Arguments = ["--now"], AskFirst = true }],
        };
        var (viewModel, window) = ShowWidget(use, new FakeProbe(), launcher: launcher);
        var card = window.Classed<Border>("host");
        var menu = card.ContextMenu!;

        var point = card.TranslatePoint(new Point(200, 4), window)!.Value;
        window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
        Headless.Settle();
        var items = menu.GetRealizedContainers().OfType<MenuItem>().ToList();

        Assert.Equal(["Reboot …"], items.Select(item => item.Header));
        var question = window.Classed<Border>("question");
        Assert.False(question.IsVisible);

        items[0].Command!.Execute(null);
        menu.Close();
        Headless.Settle();

        Assert.True(question.IsVisible);
        Assert.Equal("Run “Reboot” for build-01?", window.Classed<TextBlock>("questionText").Text);
        Assert.Empty(launcher.Started);

        window.Click(window.ButtonWith("Run"));

        Assert.False(question.IsVisible);
        Assert.Equal("~/bin/reboot-it --now", Assert.Single(launcher.Started));
        Assert.Equal("Reboot is running …", window.Classed<TextBlock>("noticeText").Text);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task WithoutHosts_InvitesToAddSome() => Headless.Run(async () =>
    {
        var store = new FakeStore();
        var overlay = new FakeOverlay();
        var viewModel = new ServerWidgetViewModel(
            new FakeProbe(), new ServerSettingsSource(store, new MachineRegistry(store, store)), overlay, overlay, TimeProvider.System);
        var window = Headless.Show(new ServerWidgetView { DataContext = viewModel });

        viewModel.Start();
        Headless.Settle();

        Assert.True(window.Classed<Border>("empty").IsVisible);
        Assert.False(window.Classed<TextBlock>("actionError").IsVisible);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task ActionOfAnotherWidget_IsChosenAskedAndRunOnTheCard() => Headless.Run(async () =>
    {
        var ran = new List<string>();
        var actions = new FakeMachineActions(new WidgetMachineAction
        {
            Id = "switch",
            Title = "Switch to …",
            Chooser = new WidgetMachineChooser
            {
                LoadingText = "Looking …",
                ChooseText = "Switch",
                Load = _ => Task.FromResult(new WidgetMachineChoices("Running Green. Switch to:", [new("a", "Blue", "0001")])),
            },
            Confirm = choice => new WidgetActionConfirmation($"Switch build-01 to {choice!.Title}?", "It takes a moment.", "Switch now"),
            Run = (choice, _) =>
            {
                ran.Add(choice!.Id);
                return Task.FromResult(WidgetActionResult.Success("build-01 runs Blue."));
            },
        });
        var (viewModel, window) = ShowWidget(new ServerMachineUse { MachineId = "build" }, new FakeProbe(), machineActions: actions);
        var host = viewModel.Hosts[0];
        await viewModel.CheckAsync(host, CancellationToken.None);
        Headless.Settle();
        Assert.Single(window.All<Button>(), button => button.Classes.Contains("more") && button.IsEffectivelyVisible);

        host.Menu.Single(entry => entry.Title == "Switch to …").Command.Execute(null);
        Headless.Settle();

        Assert.Equal("Running Green. Switch to:", window.Classed<TextBlock>("promptText").Text);
        window.Click(window.ButtonWith("Switch"));
        Assert.Equal(
            "Switch build-01 to Blue?",
            window.All<TextBlock>().Single(text => text.Classes.Contains("questionText") && text.IsEffectivelyVisible).Text);
        Assert.False(window.Classed<TextBlock>("promptText").IsVisible);
        Assert.Empty(ran);

        window.Click(window.ButtonWith("Switch now"));

        Assert.Equal(["a"], ran);
        Assert.Null(host.Prompt);
        Assert.Equal("build-01 runs Blue.", Assert.Single(host.Notices).Text);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task Sparkline_DrawsItsValuesAndNothingForASingleOne() => Headless.Run(() =>
    {
        var sparkline = new Sparkline { Stroke = Brushes.Red, Values = [50] };
        var window = Headless.Show(sparkline, 100, 40);
        window.Background = Brushes.Black;
        Assert.False(HasRed(window, row: 20));

        sparkline.Values = [50, 50, 50];
        Headless.Settle();
        Assert.True(HasRed(window, row: 20));
        Assert.False(HasRed(window, row: 5));

        // A value at the maximum is drawn inside the control, not half above it.
        sparkline.Values = [200, 200];
        Headless.Settle();
        Assert.True(HasRed(window, row: 0));
        Assert.False(HasRed(window, row: 20));
    });

    [Fact]
    public Task AddMachine_OffersTheOthersInAListThatClosesByItself() => Headless.Run(() =>
    {
        var model = Settings(chosen: 0);
        var window = Headless.Show(new ServerSettingsView { DataContext = model });
        var add = window.All<ToggleButton>().Single(button => button.Content as string == "+ Machine");

        window.Click(add);
        Assert.True(model.IsPickerOpen);
        Assert.Equal(2, Choices(window).Count);

        // A click elsewhere only closes the list.
        window.ClickAt(new Avalonia.Point(20, 600));
        Assert.False(model.IsPickerOpen);
        Assert.Empty(model.Machines);

        window.Click(add);
        window.Click(Choices(window)[1]);

        Assert.False(model.IsPickerOpen);
        Assert.Equal("db-01", Assert.Single(model.Machines).Name);
        Assert.True(model.Machines[0].IsOpen);
        Assert.False(window.Classed<StackPanel>("noMachines").IsVisible);
    });

    [Fact]
    public Task WithoutMachines_TheDisabledButtonStillTellsWhy() => Headless.Run(() =>
    {
        var model = new ServerSettingsPageViewModel(new ServerWidgetSettings(), [], new FakeProbe(), () => { });
        var window = Headless.Show(new ServerSettingsView { DataContext = model });
        var add = window.All<ToggleButton>().Single(button => button.Content as string == "+ Machine");

        var hit = window.InputHitTest(window.Middle(add)) as Control;

        Assert.False(add.IsEffectivelyEnabled);
        Assert.NotNull(hit);
        Assert.Equal("Enter a machine on the Machines page first.", ToolTip.GetTip(hit!));
        Assert.True(window.ButtonWith("Open Machines page").IsEffectivelyVisible);
    });

    [Fact]
    public Task DiskThreshold_IsTakenOverWhenTheBoxIsLeft() => Headless.Run(() =>
    {
        var model = Settings(chosen: 1);
        var stored = 0;
        model.Changed += (_, _) => stored++;
        model.Machines[0].IsOpen = true;
        var window = Headless.Show(new ServerSettingsView { DataContext = model });
        var warning = window.Classed<TextBox>("diskWarning");
        var error = window.Classed<TextBox>("diskError");

        Type(window, warning, "70");

        Assert.Equal(85, model.Machines[0].DiskWarningPercent);
        Assert.Equal(0, stored);

        error.Focus();
        Headless.Settle();

        Assert.Equal(70, model.Machines[0].DiskWarningPercent);
        Assert.Equal(1, stored);

        // Not a number: the value stays and the box is marked.
        Type(window, warning, "lots");
        error.Focus();
        Headless.Settle();

        Assert.Equal(70, model.Machines[0].DiskWarningPercent);
        Assert.True(DataValidationErrors.GetHasErrors(warning));
    });

    [Fact]
    public Task RefreshSegments_ChooseThePace() => Headless.Run(() =>
    {
        var model = Settings(chosen: 1);
        var window = Headless.Show(new ServerSettingsView { DataContext = model });
        var segments = window.All<RadioButton>().ToList();
        Assert.True(segments[1].IsChecked);

        window.Click(segments[2]);

        Assert.Equal(RefreshRate.Economical, model.Refresh);
        Assert.False(segments[1].IsChecked);
    });

    private static (ServerWidgetViewModel ViewModel, Window Window) ShowWidget(bool isPaused) =>
        ShowWidget(new ServerMachineUse { MachineId = "build", IsPaused = isPaused }, new FakeProbe());

    private static (ServerWidgetViewModel ViewModel, Window Window) ShowWidget(
        ServerMachineUse use,
        FakeProbe probe,
        FakeLauncher? launcher = null,
        IWidgetMachineActions? machineActions = null)
    {
        var store = new FakeStore();
        var machines = new MachineRegistry(store, store);
        machines.Save(new SshMachine { Id = "build", Name = "build-01", Address = "build-01" });
        store.Save("server", new ServerWidgetSettings { Machines = [use] });
        var overlay = new FakeOverlay();
        var viewModel = new ServerWidgetViewModel(
            probe, new ServerSettingsSource(store, machines), overlay, overlay, TimeProvider.System, launcher ?? new FakeLauncher(), machineActions);
        viewModel.Start();
        return (viewModel, Headless.Show(new ServerWidgetView { DataContext = viewModel }));
    }

    private static ServerSettingsPageViewModel Settings(int chosen)
    {
        SshMachine[] machines =
        [
            new() { Id = "build", Name = "build-01", Address = "build-01" },
            new() { Id = "db", Name = "db-01", Address = "db-01" },
        ];
        var uses = machines.Take(chosen).Select(machine => new ServerMachineUse { MachineId = machine.Id });
        return new ServerSettingsPageViewModel(new ServerWidgetSettings { Machines = [.. uses] }, machines, new FakeProbe());
    }

    private static List<Button> Choices(Window window) =>
        [.. window.All<Button>().Where(button => button.DataContext is SshMachine)];

    private static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.SelectAll();
        window.KeyTextInput(text);
        Headless.Settle();
    }

    private static string? Detail(Window window) => RunText(window, "online", "detail");

    private static string? IdleText(Window window) => RunText(window, "idle", "idleState");

    private static string? RunText(Window window, string card, string run) => window.Classed<Border>(card)
        .All<TextBlock>()
        .SelectMany(text => text.Inlines?.OfType<Run>() ?? [])
        .Single(inline => inline.Classes.Contains(run))
        .Text;

    private static bool HasRed(Window window, int row)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var buffer = frame.Lock();
        var scale = buffer.Size.Height / window.ClientSize.Height;
        for (var y = (int)(row * scale); y < (int)((row + 2) * scale); y++)
        {
            for (var x = 0; x < buffer.Size.Width; x++)
            {
                var pixel = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(buffer.Address, (y * buffer.RowBytes) + (x * 4));

                // Red or blue first, depending on the format; green stays low either way.
                var first = pixel & 0xFF;
                var green = (pixel >> 8) & 0xFF;
                var third = (pixel >> 16) & 0xFF;
                if (green < 60 && (first > 120 || third > 120))
                {
                    return true;
                }
            }
        }

        return false;
    }
}

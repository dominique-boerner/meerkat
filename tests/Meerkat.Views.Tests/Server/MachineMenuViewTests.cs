using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Server.ViewModels;
using Meerkat.Widgets.Server.Views;

namespace Meerkat.Views.Tests.Server;

/// <summary>The menu on the card of a machine, as the page of the widget shows it.</summary>
public class MachineMenuViewTests
{
    [Fact]
    public Task TheButtonOfACard_OpensTheMenu_WithWhatPluginsAdded() => Headless.Run(async () =>
    {
        var (viewModel, window) = ShowWidget(new FakeProbe());
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        var popup = Menu(window);
        Assert.False(popup.IsOpen);

        window.Click(More(window));
        Headless.Settle();

        Assert.True(popup.IsOpen);
        Assert.Equal(
            ["Check now", "Open terminal", "Edit machine …", "Wake up", "Restart service …", "Reboot …", "Remove machine …"],
            Entries(popup).Select(Title));
        Assert.Equal(["Acme.Wake", "Acme.Services"], Shown(popup).Where(text => text.Classes.Contains("groupTitle")).Select(text => text.Text));
        Assert.Contains("danger", Entries(popup)[^1].Classes);
        Picture(window, "menu");

        // An entry that asks swaps the list for its question, in the same place.
        Press(Entries(popup).Single(entry => Title(entry) == "Reboot …"));
        Headless.Settle();

        Assert.True(popup.IsOpen);
        Assert.Empty(Entries(popup));
        Assert.Contains("Reboot build-01?", Shown(popup).Select(text => text.Text));
        Assert.True(popup.Child!.Classed<Button>("back").IsEffectivelyVisible);
        Picture(window, "confirm");

        Press(popup.Child!.Classed<Button>("confirmButton"));
        Headless.Settle();

        Assert.Contains("build-01 reboots", Shown(popup).Select(text => text.Text));
        Picture(window, "result");
        await viewModel.StopAsync();
    });

    [Fact]
    public Task ARightClickOnACard_OpensTheSameMenu_AndEscClosesIt() => Headless.Run(async () =>
    {
        var (viewModel, window) = ShowWidget(new FakeProbe());
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        var popup = Menu(window);

        window.Classed<Border>("host").RaiseEvent(new ContextRequestedEventArgs());
        Headless.Settle();

        Assert.True(popup.IsOpen);
        Assert.NotEmpty(Entries(popup));

        popup.Child!.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Headless.Settle();

        Assert.False(popup.IsOpen);
        await viewModel.StopAsync();
    });

    [Fact]
    public Task ChoicesOfAnAction_AreListedWithAButtonEach_AndAFilterOnceTheyAreMany() => Headless.Run(async () =>
    {
        var (viewModel, window) = ShowWidget(new FakeProbe());
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();
        var popup = Menu(window);
        window.Click(More(window));
        Headless.Settle();

        Press(Entries(popup).Single(entry => Title(entry) == "Restart service …"));
        Headless.Settle();

        var choose = popup.Child!.All<Button>().Where(button => button.Classes.Contains("choose") && button.IsEffectivelyVisible).ToList();
        Assert.Equal(7, choose.Count);
        Assert.All(choose, button => Assert.Equal("Restart", button.Content));
        Assert.True(popup.Child!.Classed<TextBox>("filter").IsEffectivelyVisible);
        Picture(window, "pick");
        await viewModel.StopAsync();
    });

    [Fact]
    public Task AMachineThatIsOff_ShowsTheButtonThatWakesIt_AndSaysOnTheCardHowItWent() => Headless.Run(async () =>
    {
        var probe = new FakeProbe { Failure = new ProbeException(ProbeFailureKind.Unreachable, "SSH timeout") { IsNoAnswer = true } };
        var (viewModel, window) = ShowWidget(probe, mayBeOff: true);
        await viewModel.CheckAsync(viewModel.Hosts[0], CancellationToken.None);
        Headless.Settle();

        var wake = window.ButtonWith("Wake up");
        Assert.False(window.Classed<Button>("cardLine").IsVisible);

        window.Click(wake);
        Headless.Settle();

        Assert.False(Menu(window).IsOpen);
        Assert.True(window.Classed<Button>("cardLine").IsVisible);
        Assert.Equal("Magic packet sent to build-01", window.Classed<TextBlock>("cardLineText").Text);
        Picture(window, "offline");
        await viewModel.StopAsync();
    });

    private static Popup Menu(Window window) => window.GetVisualDescendants().OfType<Popup>().First(popup => popup.Classes.Contains("machineMenu"));

    /// <summary>The button of the card that is shown; every state of a card has one.</summary>
    private static Button More(Window window) => window.All<Button>().Single(button => button.Classes.Contains("more") && button.IsEffectivelyVisible);

    private static List<Button> Entries(Popup popup) =>
        [.. popup.Child!.All<Button>().Where(button => button.Classes.Contains("entry") && button.IsEffectivelyVisible)];

    private static string? Title(Button entry) => entry.All<TextBlock>().Last().Text;

    private static List<TextBlock> Shown(Popup popup) => [.. popup.Child!.All<TextBlock>().Where(text => text.IsEffectivelyVisible)];

    /// <summary>What a click on a button of the menu does; the menu is no part of the window a test can click into.</summary>
    private static void Press(Button button)
    {
        Assert.True(button.IsEffectivelyVisible);
        button.Command!.Execute(button.CommandParameter);
    }

    // Set MEERKAT_PICTURES to a folder to see what the tests see.
    private static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            Headless.Settle(window);
            using var file = File.Create(Path.Combine(folder, $"machine-{name}-{Guid.NewGuid().ToString("N")[..6]}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private static (ServerWidgetViewModel ViewModel, Window Window) ShowWidget(FakeProbe probe, bool mayBeOff = false)
    {
        var store = new FakeStore();
        var machines = new MachineRegistry(store, store);
        machines.Save(new SshMachine { Id = "build", Name = "build-01", Address = "build-01" });
        store.Save("server", new ServerWidgetSettings { Machines = [new ServerMachineUse { MachineId = "build", MayBeOff = mayBeOff }] });
        var overlay = new FakeOverlay();
        var viewModel = new ServerWidgetViewModel(
            probe, new ServerSettingsSource(store, machines), overlay, overlay, TimeProvider.System, machines, new PluginActions());
        viewModel.Start();
        return (viewModel, Headless.Show(new ServerWidgetView { DataContext = viewModel }, 640, 520));
    }

    /// <summary>What two plugins offer for every machine: one that wakes it, one that looks after its services.</summary>
    private sealed class PluginActions : IMeerkatMachines
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public IMachineActions Actions => throw new NotSupportedException();

        public IReadOnlyList<WidgetMachineActionOffer> ActionsFor(WidgetMachine machine) =>
        [
            new("Acme.Wake", new WidgetMachineAction
            {
                Id = "wake",
                Title = "Wake up",
                ShowOnOfflineCard = true,
                Run = (_, _) => Task.FromResult(WidgetActionResult.Success($"Magic packet sent to {machine.Name}")),
            }),
            new("Acme.Services", new WidgetMachineAction
            {
                Id = "restart",
                Title = "Restart service …",
                Chooser = new WidgetMachineChooser
                {
                    LoadingText = "Looking for services …",
                    ChooseText = "Restart",
                    Load = _ => Task.FromResult(new WidgetMachineChoices(
                        "7 services run on the machine.",
                        [.. new[] { "nginx", "postgres", "redis", "sshd", "cron", "docker", "node-exporter" }.Select(name => new WidgetMachineChoice(name, name, "active"))])),
                },
                Run = (choice, _) => Task.FromResult(WidgetActionResult.Success($"{choice!.Title} restarted")),
            }),
            new("Acme.Services", new WidgetMachineAction
            {
                Id = "reboot",
                Title = "Reboot …",
                Confirm = _ => new WidgetActionConfirmation($"Reboot {machine.Name}?", "Everyone who is signed in is thrown out.", "Reboot"),
                Run = (_, _) => Task.FromResult(WidgetActionResult.Success($"{machine.Name} reboots", "Back in about a minute.")),
            }),
        ];
    }
}

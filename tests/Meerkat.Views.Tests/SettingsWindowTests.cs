using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Meerkat.App.Overlay;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.Platform;
using Meerkat.Ssh;
using Meerkat.Tests.App;
using Meerkat.Tests.Server;

namespace Meerkat.Views.Tests;

public sealed class SettingsWindowTests : IDisposable
{
    private readonly UpdateTestContext _updates = new();

    public void Dispose() => _updates.Dispose();

    [Fact]
    public Task Window_ShowsTheGeneralPage_AndThePageOfAWidgetOnceItIsChosen() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();

        var texts = Texts(window);
        Assert.Contains("HOTKEYS", texts);
        Assert.Contains("Open/close panel", texts);
        Assert.DoesNotContain("page of the notes", texts);

        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        texts = Texts(window);
        Assert.Contains("page of the notes", texts);
        Assert.DoesNotContain("HOTKEYS", texts);
        window.Close();
    });

    [Fact]
    public Task MachinesPage_IsShownWhenItIsChosen() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();
        Assert.Empty(window.Visible<MachinesView>());

        viewModel.SelectMachines();
        Headless.Settle(window);

        Assert.Single(window.Visible<MachinesView>());
        window.Close();
    });

    [Fact]
    public Task Escape_ClosesTheWindow_ButNotWhileAHotkeyIsRecorded() => Headless.Run(() =>
    {
        var suspended = 0;
        var (window, _) = Show(() =>
        {
            suspended++;
            return new Resume(() => suspended--);
        });
        var closed = false;
        window.Closed += (_, _) => closed = true;
        var box = window.Visible<HotkeyBox>().First();

        window.Click(box);
        Assert.True(box.IsRecording);
        Assert.Equal(1, suspended);

        // The field keeps Escape for itself: it only ends the recording.
        window.Press(Key.Escape);
        Assert.False(box.IsRecording);
        Assert.Equal(0, suspended);
        Assert.False(closed);

        window.Press(Key.Escape);
        Assert.True(closed);
    });

    [Fact]
    public Task HotkeyField_RecordsACombination() => Headless.Run(() =>
    {
        var box = new HotkeyBox { Hotkey = "Ctrl+Alt+M" };
        var started = 0;
        var stopped = 0;
        box.RecordingStarted += (_, _) => started++;
        box.RecordingStopped += (_, _) => stopped++;
        var window = Headless.Show(box, 300, 100);
        box.Focus();
        Headless.Settle(window);

        window.Press(Key.Enter);
        Assert.True(box.IsRecording);
        Assert.Equal("Press a combination …", box.DisplayText);

        window.KeyPress(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, null);
        Assert.Equal($"{ShortcutGesture.FormatModifiers(ShortcutModifiers.Control)}+…", box.DisplayText);
        window.KeyRelease(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);

        window.Press(Key.J, RawInputModifiers.Control | RawInputModifiers.Alt);
        Assert.False(box.IsRecording);
        Assert.Equal("Ctrl+Alt+J", box.Hotkey);
        Assert.Equal("Ctrl+Alt+J", box.DisplayText);

        // Escape keeps what was there.
        window.Press(Key.Enter);
        window.Press(Key.Escape);
        Assert.Equal("Ctrl+Alt+J", box.Hotkey);
        Assert.Equal((2, 2), (started, stopped));

        box.Hotkey = string.Empty;
        Assert.Equal("Not set", box.DisplayText);
        window.Close();
    });

    [Fact]
    public Task PluginsPage_ListsWhatOthersBuilt_OnceItIsAskedFor() => Headless.Run(() =>
    {
        var source = new ListSource();
        var opened = new List<Uri>();
        var (window, viewModel) = Show(registry: new PluginRegistryViewModel(source, ["Acme.Deploys"], "windows", 2, opened.Add));

        // The page of the shell says nothing about plugins any more: they have a page of their own.
        Assert.DoesNotContain("INSTALLED", Texts(window));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Open plugins folder");

        viewModel.SelectPlugins();
        Headless.Settle(window);

        // Nobody is asked for the list by opening the page.
        Assert.Equal(0, source.Asked);
        var texts = Texts(window);
        Assert.Contains("INSTALLED", texts);
        Assert.Contains("No plugin is installed.", texts);
        Assert.Contains("AVAILABLE", texts);
        Assert.DoesNotContain("Deploys", texts);
        Assert.DoesNotContain("HOTKEYS", texts);
        Assert.NotNull(window.ButtonWith("Open plugins folder"));
        Assert.Empty(window.Visible<TextBox>());

        window.Click(window.ButtonWith("Show what others built"));
        Headless.Settle(window);

        Assert.Equal(1, source.Asked);
        texts = Texts(window);
        Assert.Contains("Deploys", texts);
        Assert.Contains("by Acme", texts);
        Assert.Contains("Says which version runs where.", texts);
        Assert.Contains("Windows · Linux", texts);
        Assert.Contains("Installed.", texts);
        Assert.Contains("Printer", texts);
        Assert.Contains("Runs on Linux only.", texts);
        Assert.NotNull(window.ButtonWith("Read the list again"));

        window.Click(window.Visible<Button>().First(button => button.Content as string == "Open repository"));
        Assert.Equal([new Uri("https://example.org/acme/deploys")], opened);

        // The search leaves the cards that have what was typed.
        var search = window.Visible<TextBox>().Single();
        search.Focus();
        Headless.Settle(window);
        window.Type("printer");

        texts = Texts(window);
        Assert.Contains("Printer", texts);
        Assert.DoesNotContain("Deploys", texts);
        Assert.Single(window.Visible<Button>(), button => button.Content as string == "Open repository");

        window.Type(" nowhere");
        Assert.Contains("Nothing on the list matches.", Texts(window));
        window.Close();
    });

    [Fact]
    public Task PluginsPage_ShowsWhatIsInstalled_WhereNoRegistryWasHandedOver() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();

        viewModel.SelectPlugins();
        Headless.Settle(window);

        Assert.Contains("INSTALLED", Texts(window));
        Assert.DoesNotContain("AVAILABLE", Texts(window));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Show what others built");
        window.Close();
    });

    private (SettingsWindow Window, SettingsViewModel ViewModel) Show(Func<IDisposable>? suspendHotkeys = null, PluginRegistryViewModel? registry = null)
    {
        var store = new FakeStore();
        var machines = new MachinesPageViewModel(new MachineRegistry(store, store), new FakeSshClient(), ["build"]);
        var notes = new WidgetPageViewModel("notes", "Notes", isEnabled: true, new TextBlock { Text = "page of the notes" });
        var viewModel = new SettingsViewModel(
            _updates.Settings,
            [new MonitorOption(null, "Primary monitor")],
            [notes],
            _updates.ViewModel,
            machines,
            [new WidgetHotkeyViewModel("notes/quick-note", "Quick note", "Notes", "Ctrl+Alt+N", "notes")])
        {
            SuspendHotkeys = suspendHotkeys,
            Registry = registry,
        };
        var window = new SettingsWindow { DataContext = viewModel };
        window.Show();
        Headless.Settle(window);
        return (window, viewModel);
    }

    private static List<string?> Texts(Window window) => [.. window.Visible<TextBlock>().Select(text => text.Text)];

    private sealed class Resume(Action resume) : IDisposable
    {
        public void Dispose() => resume();
    }

    private sealed class ListSource : Meerkat.App.Plugins.IPluginListSource
    {
        public int Asked { get; private set; }

        public Task<string> ReadAsync(CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(
                "<Plugins xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\">" +
                "<Plugin><Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says which version runs where.</Description>" +
                "<Repository>https://example.org/acme/deploys</Repository><Platforms><Platform>windows</Platform><Platform>linux</Platform></Platforms><Contracts>2</Contracts></Plugin>" +
                "<Plugin><Id>Home.Printer</Id><Name>Printer</Name><Author>Somebody</Author><Description>Watches a printer.</Description>" +
                "<Repository>https://example.org/home/printer</Repository><Platforms><Platform>linux</Platform></Platforms><Contracts>2</Contracts></Plugin>" +
                "</Plugins>");
        }
    }
}

using System.IO;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.Platform;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;
using Meerkat.Tests.Server;

namespace Meerkat.Tests.App;

/// <summary>What the settings of the shell refuse to store, and how the shell passes its state on to the widgets.</summary>
public sealed class ShellSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));
    private readonly UpdateTestContext _updates = new();

    private string FilePath => Path.Combine(_directory, "settings.json");

    public void Dispose()
    {
        _updates.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ---- Hotkeys ----

    [Fact]
    public void AHotkeyWithoutModifier_IsNotStored()
    {
        var viewModel = CreateViewModel();
        var applied = 0;
        viewModel.Applied += (_, _) => applied++;
        var before = new SettingsService(FilePath).Current.TogglePanelHotkey;

        // A single key as a global hotkey would be taken from every other program.
        viewModel.TogglePanelHotkey = "O";

        Assert.Equal($"Not stored: hotkeys need at least one modifier and a key, e.g. {ShortcutGesture.ToDisplayText("Ctrl+Alt+O")}.", viewModel.ErrorMessage);
        Assert.Equal(0, applied);
        Assert.Equal(before, new SettingsService(FilePath).Current.TogglePanelHotkey);

        // Put right, it is stored and the complaint is gone.
        viewModel.TogglePanelHotkey = "Ctrl+Alt+O";
        Assert.Null(viewModel.ErrorMessage);
        Assert.Equal(1, applied);
    }

    [Fact]
    public void TwoHotkeysWithTheSameCombination_AreNotStored()
    {
        var viewModel = CreateViewModel();
        viewModel.TogglePanelHotkey = "Ctrl+Alt+O";

        // Windows gives a combination to one hotkey only; the other would silently do nothing.
        viewModel.ToggleVisibilityHotkey = "Ctrl+Alt+O";

        Assert.Equal("Not stored: every hotkey needs its own combination.", viewModel.ErrorMessage);
        Assert.NotEqual(
            new SettingsService(FilePath).Current.TogglePanelHotkey,
            new SettingsService(FilePath).Current.ToggleVisibilityHotkey);
    }

    [Fact]
    public void TheHotkeysOfWidgets_AreJudgedLikeThoseOfTheShell()
    {
        var quickNote = new WidgetHotkeyViewModel("notes/quick-note", "Quick note", "Notes", "Ctrl+Alt+N", "notes");
        var viewModel = new SettingsViewModel(
            new SettingsService(FilePath),
            [new MonitorOption(null, "Primary monitor")],
            [new WidgetPageViewModel("notes", "Notes", isEnabled: true)],
            _updates.ViewModel,
            widgetHotkeys: [quickNote]);
        viewModel.TogglePanelHotkey = "Ctrl+Alt+O";

        quickNote.Gesture = "N";
        Assert.StartsWith("Not stored: hotkeys need at least one modifier", viewModel.ErrorMessage);

        quickNote.Gesture = "Ctrl+Alt+O";
        Assert.Equal("Not stored: every hotkey needs its own combination.", viewModel.ErrorMessage);

        quickNote.Gesture = "Ctrl+Alt+Q";
        Assert.Null(viewModel.ErrorMessage);
        Assert.Equal("Ctrl+Alt+Q", new SettingsService(FilePath).Current.WidgetHotkeys["notes/quick-note"]);
    }

    // ---- Widgets that are not there ----

    [Fact]
    public void ADisabledWidgetThatIsNotThere_StaysDisabled()
    {
        var before = new SettingsService(FilePath);
        before.Current.DisabledWidgets = ["acme", "docker"];
        before.Save();
        var docker = new WidgetPageViewModel("docker", "Docker", isEnabled: false);
        var viewModel = new SettingsViewModel(
            new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [docker], _updates.ViewModel);

        // Storing anything writes the list anew; "acme" belongs to a plugin that could not be loaded.
        viewModel.Opacity = 0.42;
        Assert.Equal(["acme", "docker"], new SettingsService(FilePath).Current.DisabledWidgets);

        docker.IsEnabled = true;
        Assert.Equal(["acme"], new SettingsService(FilePath).Current.DisabledWidgets);
    }

    // ---- Full screen ----

    [Fact]
    public void FullScreen_IsStoredOnlyWhereTheUserChoseOtherwiseThanTheWidget()
    {
        var board = new WidgetPageViewModel("board", "Board", isEnabled: true) { PrefersFullScreen = true, IsFullScreen = true };
        var git = new WidgetPageViewModel("git", "Git", isEnabled: true);
        _ = new SettingsViewModel(
            new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [board, git], _updates.ViewModel);
        Assert.False(board.IsFullScreenChanged);

        board.IsFullScreen = false;
        git.IsFullScreen = true;

        Assert.True(board.IsFullScreenChanged);
        Assert.True(git.IsFullScreenChanged);
        Assert.Equal(new Dictionary<string, bool> { ["board"] = false, ["git"] = true }, new SettingsService(FilePath).Current.WidgetFullScreen);

        // Back to what the widget suggests, the widget decides again.
        board.IsFullScreen = true;
        Assert.Equal(new Dictionary<string, bool> { ["git"] = true }, new SettingsService(FilePath).Current.WidgetFullScreen);
    }

    [Fact]
    public void FullScreenChosenForAWidgetThatIsNotThere_IsKept()
    {
        var before = new SettingsService(FilePath);
        before.Current.WidgetFullScreen = new Dictionary<string, bool> { ["acme"] = true, ["git"] = true };
        before.Save();
        var git = new WidgetPageViewModel("git", "Git", isEnabled: true) { IsFullScreen = true };
        _ = new SettingsViewModel(
            new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [git], _updates.ViewModel);

        git.IsFullScreen = false;

        Assert.Equal(new Dictionary<string, bool> { ["acme"] = true }, new SettingsService(FilePath).Current.WidgetFullScreen);
    }

    [Theory]
    [InlineData("docker,acme,git,deploys,notes", "docker,git,notes", "docker,acme,git,deploys,notes")]
    [InlineData("docker,acme,git,deploys,notes", "notes,git,docker", "notes,git,deploys,docker,acme")]
    [InlineData("acme,deploys,docker", "docker,git", "acme,deploys,docker,git")]
    [InlineData("", "docker,git", "docker,git")]
    public void TheOrderOfWidgets_KeepsThoseThatAreNotThere(string stored, string present, string expected) =>
        Assert.Equal(Split(expected), AbsentWidgets.KeepOrder(Split(stored), Split(present)));

    private static string[] Split(string ids) => ids.Split(',', StringSplitOptions.RemoveEmptyEntries);

    // ---- What is stored ----

    [Fact]
    public void SettingsThatCannotBeWritten_AreReportedAndNotAnnounced()
    {
        // The folder the file belongs into is a file itself, as after a botched restore.
        Directory.CreateDirectory(_directory);
        var blocked = Path.Combine(_directory, "blocked");
        File.WriteAllText(blocked, "not a folder");
        var viewModel = new SettingsViewModel(
            new SettingsService(Path.Combine(blocked, "settings.json")), [new MonitorOption(null, "Primary monitor")], [], _updates.ViewModel);
        var applied = 0;
        viewModel.Applied += (_, _) => applied++;

        viewModel.Opacity = 0.5;

        // Nobody is told of a change that would be gone after the next start.
        Assert.StartsWith("Not stored: ", viewModel.ErrorMessage);
        Assert.Equal(0, applied);
    }

    [Fact]
    public void TheMonitorAndTheOpacity_AreStoredAsChosen()
    {
        var second = new MonitorOption(@"\\.\DISPLAY2", "Monitor 2");
        var viewModel = new SettingsViewModel(
            new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor"), second], [], _updates.ViewModel);

        viewModel.SelectedMonitor = second;
        viewModel.Opacity = 0.42;

        var stored = new SettingsService(FilePath).Current;
        Assert.Equal((@"\\.\DISPLAY2", 0.42), (stored.Monitor, stored.Opacity));
        Assert.Equal($"42 %", viewModel.OpacityText);

        // A monitor that is not connected any more falls back to the first, instead of showing nothing chosen.
        var reopened = new SettingsViewModel(new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [], _updates.ViewModel);
        Assert.Null(reopened.SelectedMonitor.DeviceName);
    }

    [Fact]
    public void TheMachinesPage_HasItsEntryAndCanBeGoneToDirectly()
    {
        var registry = new MachineRegistry(new InMemoryWidgetSettingsStore(), new InMemorySecretStore());
        var docker = new WidgetPageViewModel("docker", "Docker", isEnabled: true);
        var viewModel = new SettingsViewModel(
            new SettingsService(FilePath),
            [new MonitorOption(null, "Primary monitor")],
            [docker],
            _updates.ViewModel,
            new MachinesPageViewModel(registry, new FakeSshClient(), []));
        Assert.Equal(["General", "Machines", "Shortcuts", "Plugins", "About", "Docker"], viewModel.NavigationItems.Select(item => item.Title));
        viewModel.SelectWidget("docker");

        // Where a widget sends the user to enter a machine first.
        viewModel.SelectMachines();

        Assert.True(viewModel.IsMachinesSelected);
        Assert.False(viewModel.IsGeneralSelected);
        Assert.Null(viewModel.SelectedWidget);
        Assert.Equal("Machines", viewModel.PageTitle);
        Assert.Equal([false, true, false, false, false, false], viewModel.NavigationItems.Select(item => item.IsSelected));

        // An unknown widget changes nothing.
        viewModel.SelectWidget("gone");
        Assert.True(viewModel.IsMachinesSelected);
    }

    [Fact]
    public void TheEntryOfTheMachines_SaysHowManyThereAre()
    {
        var registry = new MachineRegistry(new InMemoryWidgetSettingsStore(), new InMemorySecretStore());
        var machines = new MachinesPageViewModel(registry, new FakeSshClient(), []);
        var viewModel = new SettingsViewModel(
            new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [], _updates.ViewModel, machines);
        var entry = viewModel.NavigationItems[1];

        // None is not a number worth showing.
        Assert.Null(entry.Count);

        machines.Machines.Add(new SshMachine { Name = "build", Address = "build.example" });

        Assert.Equal("1", entry.Count);
    }

    [Fact]
    public void TheShortcuts_HaveAPageOfTheirOwn_AndTheGeneralPageNamesThem()
    {
        var viewModel = CreateViewModel();
        // Named as the keyboard of the computer the tests run on names them: a Mac has other names for its keys.
        string Shown(string stored) => ShortcutGesture.ToDisplayText(stored);
        Assert.Equal(string.Join("  ·  ", Shown("Ctrl+Alt+M"), Shown("Ctrl+Alt+A"), Shown("Ctrl+Alt+H")), viewModel.ShortcutSummary);
        var told = new List<string?>();
        viewModel.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        viewModel.TogglePanelHotkey = "Ctrl+Alt+P";

        Assert.Contains(nameof(SettingsViewModel.ShortcutSummary), told);
        Assert.StartsWith(Shown("Ctrl+Alt+P"), viewModel.ShortcutSummary, StringComparison.Ordinal);

        viewModel.ShowShortcutsCommand.Execute(null);

        Assert.True(viewModel.IsShortcutsSelected);
        Assert.False(viewModel.IsGeneralSelected);
        Assert.Equal("Shortcuts", viewModel.PageTitle);
        Assert.Equal("Keys that open Meerkat from any window. Click one to change it.", viewModel.PageSubtitle);
    }

    [Fact]
    public void WhereTheDesktopHandsOutTheShortcuts_ThePageSaysSo()
    {
        var viewModel = new SettingsViewModel(
            new SettingsService(FilePath),
            [new MonitorOption(null, "Primary monitor")],
            [],
            _updates.ViewModel,
            shortcutAssignment: Meerkat.Platform.ShortcutAssignment.BySystem);

        viewModel.SelectShortcuts();

        Assert.Equal(
            "Keys that open Meerkat from any window. Your desktop hands them out; its settings are where the keys are changed.",
            viewModel.PageSubtitle);
    }

    [Fact]
    public void TheLook_IsStoredAsItIsChosen()
    {
        var viewModel = CreateViewModel();
        Assert.True(viewModel.IsLookDark);

        viewModel.IsLookLight = true;

        // The button that was let go of says so too, and must not take the choice back.
        viewModel.IsLookDark = false;
        Assert.Equal(Look.Light, new SettingsService(FilePath).Current.Look);
        Assert.False(viewModel.IsLookDark);
    }

    [Fact]
    public void TheAdvancedSettings_SayHowManyWereChanged_AndGoBackToTheirDefaults()
    {
        var viewModel = CreateViewModel();
        var advanced = viewModel.GeneralAdvanced;
        Assert.Equal("(5)", advanced.CountText);
        Assert.Null(advanced.ChangedText);
        Assert.False(viewModel.IsOpacityChanged);
        var told = new List<string?>();
        advanced.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        viewModel.Opacity = 0.5;
        viewModel.ShowStatusBar = false;

        Assert.True(viewModel.IsOpacityChanged);
        Assert.True(viewModel.IsShowStatusBarChanged);
        Assert.Equal("2 changed", advanced.ChangedText);

        viewModel.AlwaysShowAllSources = true;
        Assert.True(viewModel.IsAlwaysShowAllSourcesChanged);
        Assert.Equal("3 changed", advanced.ChangedText);
        Assert.True(new SettingsService(FilePath).Current.AlwaysShowAllSources);
        Assert.Contains(nameof(AdvancedSettingsViewModel.ChangedText), told);

        viewModel.KeepDistanceFromScreenEdges = false;
        Assert.True(viewModel.IsKeepDistanceFromScreenEdgesChanged);
        Assert.Equal("4 changed", advanced.ChangedText);
        Assert.False(new SettingsService(FilePath).Current.KeepDistanceFromScreenEdges);

        viewModel.PanelFullHeight = true;
        Assert.True(viewModel.IsPanelFullHeightChanged);
        Assert.Equal("5 changed", advanced.ChangedText);
        Assert.True(new SettingsService(FilePath).Current.PanelFullHeight);

        advanced.ResetCommand.Execute(null);

        Assert.Null(advanced.ChangedText);
        var stored = new SettingsService(FilePath).Current;
        Assert.Equal((0.9, true, false, true), (stored.Opacity, stored.ShowStatusBar, stored.AlwaysShowAllSources, stored.KeepDistanceFromScreenEdges));
        Assert.False(stored.PanelFullHeight);
    }

    [Fact]
    public void WhatCannotBeSetOnThePage_IsNeitherCountedNorReset()
    {
        var settings = new SettingsService(FilePath);
        settings.Current.ShowStatusBar = false;
        var viewModel = new SettingsViewModel(
            settings, [new MonitorOption(null, "Primary monitor")], [], _updates.ViewModel, canSwitchOffStatusBar: false);
        Assert.Equal("(4)", viewModel.GeneralAdvanced.CountText);
        Assert.Null(viewModel.GeneralAdvanced.ChangedText);

        viewModel.Opacity = 0.5;
        viewModel.GeneralAdvanced.ResetCommand.Execute(null);

        // What the file says about the bar is kept for a session that can show notifications again.
        Assert.Equal((0.9, false), (settings.Current.Opacity, settings.Current.ShowStatusBar));
    }

    [Fact]
    public void TheAdvancedSettingsOfTheUpdates_AreCountedAndResetOnTheirOwn()
    {
        var viewModel = CreateViewModel();
        var announced = 0;
        viewModel.UpdateSettingsApplied += (_, _) => announced++;

        viewModel.DownloadUpdatesInBackground = false;

        Assert.Equal("1 changed", viewModel.UpdateAdvanced.ChangedText);
        Assert.Null(viewModel.GeneralAdvanced.ChangedText);

        viewModel.UpdateAdvanced.ResetCommand.Execute(null);

        Assert.Null(viewModel.UpdateAdvanced.ChangedText);
        Assert.True(new SettingsService(FilePath).Current.Updates.DownloadInBackground);
        Assert.Equal(2, announced);
    }

    [Fact]
    public void TheChannel_IsOneOfTwoChoices()
    {
        var viewModel = CreateViewModel();
        Assert.True(viewModel.IsStableChannel);
        Assert.False(viewModel.IsPrereleaseChannel);

        // What a group of choices does: the one that is left says so first, then the one that is taken.
        viewModel.IsStableChannel = false;
        Assert.True(viewModel.IsStableChannel);
        viewModel.IsPrereleaseChannel = true;

        Assert.False(viewModel.IsStableChannel);
        Assert.True(viewModel.IsPrereleaseChannel);
        Assert.Equal(UpdateChannel.Prerelease, new SettingsService(FilePath).Current.Updates.Channel);
    }

    [Fact]
    public void AProblemIsReported_AndTheLogOpened_FromThePageAboutMeerkat()
    {
        var opened = new List<object>();
        var viewModel = new SettingsViewModel(new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [], _updates.ViewModel)
        {
            OpenUrl = opened.Add,
            OpenLog = () => opened.Add("log"),
        };

        viewModel.ReportProblemCommand.Execute(null);
        viewModel.ShowLogCommand.Execute(null);

        Assert.Equal([new Uri("https://github.com/dominique-boerner/meerkat/issues/new/choose"), "log"], opened);
        Assert.StartsWith("1.0.0 · ", viewModel.VersionLine, StringComparison.Ordinal);
        Assert.Contains(" · .NET ", viewModel.VersionLine, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePluginsFolder_IsOpenedOnRequest()
    {
        var opened = 0;
        var viewModel = new SettingsViewModel(new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [], _updates.ViewModel)
        {
            OpenPluginsFolder = () => opened++,
        };

        viewModel.OpenPluginsCommand.Execute(null);

        Assert.Equal(1, opened);
        Assert.False(viewModel.HasPlugins);
    }

    // ---- The file ----

    [Fact]
    public async Task AChangeMadeToTheFileFromOutside_IsTakenOverOnceItHasSettled()
    {
        using var service = new SettingsService(FilePath);
        service.Save();
        var reloads = 0;
        service.Reloaded += (_, _) => Interlocked.Increment(ref reloads);
        service.Watch(reload => reload());
        service.Watch(reload => reload());

        // Written the way an editor does it: in steps, and halfway through it is no valid file.
        File.WriteAllText(FilePath, "{");
        var editor = new SettingsService(Path.Combine(_directory, "edited.json"));
        editor.Current.Opacity = 0.5;
        editor.Save();
        File.Copy(editor.FilePath, FilePath, overwrite: true);

        await WaitUntilAsync(() => Volatile.Read(ref reloads) > 0);
        Assert.Equal(0.5, service.Current.Opacity);

        // What Meerkat wrote itself is not news to it.
        var after = Volatile.Read(ref reloads);
        service.Current.Opacity = 0.7;
        service.Save();
        await Task.Delay(1000);
        Assert.Equal(after, Volatile.Read(ref reloads));
    }

    // The reload is dispatched to the UI thread, which is gone once Meerkat ends: nothing may reach for it then.
    [Fact]
    public async Task OnceTheWatchingIsStopped_AChangeToTheFileIsDispatchedNowhere()
    {
        using var service = new SettingsService(FilePath);
        service.Save();
        var dispatched = 0;
        service.Watch(_ => Interlocked.Increment(ref dispatched));

        // Seen, and not yet read: the file has to settle first.
        var editor = new SettingsService(Path.Combine(_directory, "edited.json"));
        editor.Current.Opacity = 0.5;
        editor.Save();
        File.Copy(editor.FilePath, FilePath, overwrite: true);
        service.StopWatching();

        File.Copy(editor.FilePath, FilePath, overwrite: true);
        await Task.Delay(1000);

        Assert.Equal(0, Volatile.Read(ref dispatched));

        // Stopping twice is fine, and it can be followed again.
        service.StopWatching();
        service.Watch(_ => Interlocked.Increment(ref dispatched));
        File.WriteAllText(FilePath, "{}");
        await WaitUntilAsync(() => Volatile.Read(ref dispatched) > 0);
    }

    [Fact]
    public void WidgetSettingsThatDoNotFit_GiveWayToTheDefaults()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, """{ "WidgetSettings": { "notes": "not an object", "git": { "Name": "kept" } } }""");
        var service = new SettingsService(FilePath);

        // A widget must start with something, also after its part of the file was edited into nonsense.
        Assert.Null(service.Load<Sample>("notes").Name);
        Assert.Equal("kept", service.Load<Sample>("git").Name);
        Assert.Null(service.Load<Sample>("unknown").Name);
        Assert.Equal(FilePath, service.FilePath);
    }

    // ---- What the shell tells the widgets ----

    [Fact]
    public void TheStateOfTheOverlay_IsAnnouncedOnlyWhenItChanged()
    {
        var state = new OverlayState();
        var changes = 0;
        state.Changed += (_, _) => changes++;

        state.SetVisible(true);
        state.SetVisible(true);
        state.SetPanelOpen(true);
        state.SetPanelOpen(true);
        Assert.Equal(2, changes);
        Assert.True(state.IsVisible);
        Assert.True(state.IsPanelOpen);

        // Widgets stop polling while Meerkat is hidden, so they must hear of it.
        state.SetVisible(false);
        state.SetPanelOpen(false);
        Assert.Equal(4, changes);

        state.SetHotkeyTexts("Ctrl+Alt+O", "Ctrl+Alt+H");
        Assert.Equal(("Ctrl+Alt+O", "Ctrl+Alt+H"), (state.PanelHotkeyText, state.VisibilityHotkeyText));
        Assert.Equal(5, changes);
    }

    [Fact]
    public void WhatWidgetsAskOfTheShell_IsPassedOn()
    {
        var commands = new OverlayCommands(new ErrorLog(Path.Combine(_directory, "error.log")));
        var requests = new List<string>();
        commands.SettingsRequested += (_, _) => requests.Add("settings");
        commands.MachinesRequested += (_, _) => requests.Add("machines");
        commands.WidgetRequested += (_, widgetId) => requests.Add($"widget {widgetId}");

        commands.OpenSettings();
        commands.OpenMachines();
        commands.ShowWidget("docker");

        Assert.Equal(["settings", "machines", "widget docker"], requests);
    }

    [Fact]
    public void OnlyWebAddresses_AreHandedToWindows()
    {
        var logFile = Path.Combine(_directory, "error.log");
        var commands = new OverlayCommands(new ErrorLog(logFile));

        // Widgets pass on addresses they got from servers. Anything but a web address could start a
        // program, so it is dropped without a word; nothing here may open, and nothing is logged.
        commands.OpenUrl(new Uri("file:///C:/Windows/System32/calc.exe"));
        commands.OpenUrl(new Uri("ms-settings:display"));
        commands.OpenUrl(new Uri("/relative/path", UriKind.Relative));

        Assert.False(File.Exists(logFile));
    }

    private SettingsViewModel CreateViewModel() =>
        new(new SettingsService(FilePath), [new MonitorOption(null, "Primary monitor")], [], _updates.ViewModel);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.True(condition());
    }

    private sealed class Sample
    {
        public string? Name { get; set; }
    }
}

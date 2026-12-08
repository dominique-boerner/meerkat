using Avalonia;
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
    public Task GeneralPage_OffersToHideMeerkatFromScreenCapture_WhereThatCanBeDone() => Headless.Run(() =>
    {
        const string label = "Hide Meerkat from screen sharing and recordings";
        var (window, viewModel) = Show();
        var applied = 0;
        viewModel.Applied += (_, _) => applied++;
        var box = window.Visible<CheckBox>().Single(box => box.Content as string == label);
        Assert.False(box.IsChecked);

        window.Click(box);

        Assert.True(_updates.Settings.Current.HideFromScreenCapture);
        Assert.Equal(1, applied);
        window.Close();

        // A system that cannot leave a window out of what is captured is not offered the choice.
        (window, _) = Show(canHideFromScreenCapture: false);
        Assert.DoesNotContain(window.Visible<CheckBox>(), box => box.Content as string == label);
        window.Close();
    });

    [Fact]
    public Task GeneralPage_OffersToSwitchTheStatusBarOff_WhereNotificationsCanStandIn() => Headless.Run(() =>
    {
        const string label = "Show the status bar";
        var (window, viewModel) = Show();
        var applied = 0;
        viewModel.Applied += (_, _) => applied++;
        var box = window.Visible<CheckBox>().Single(box => box.Content as string == label);
        Assert.True(box.IsChecked);

        window.Click(box);

        Assert.False(_updates.Settings.Current.ShowStatusBar);
        Assert.Equal(1, applied);
        window.Close();

        // Without notifications nothing would tell what goes wrong, so the bar is not to be switched off.
        (window, viewModel) = Show(canSwitchOffStatusBar: false);
        Assert.DoesNotContain(window.Visible<CheckBox>(), box => box.Content as string == label);

        // What the file says is kept for a session that has them again.
        viewModel.Opacity = 0.5;
        Assert.False(_updates.Settings.Current.ShowStatusBar);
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
    public Task PluginsPage_TakesAListOfOnesOwn_AndLetsItGoAgain() => Headless.Run(() =>
    {
        var chosen = new List<Meerkat.App.Plugins.PluginListChoice>();
        var registry = new PluginRegistryViewModel(
            new ListSource(), [], "windows", 2, _ => { }, choose: chosen.Add, wait: (_, _) => Task.CompletedTask);
        var (window, viewModel) = Show(registry: registry);
        viewModel.SelectPlugins();
        Headless.Settle(window);

        // The lists take no room on the page until they are asked for.
        var texts = Texts(window);
        Assert.Contains("from Meerkat plugin list", texts);
        Assert.Contains("· not read yet", texts);
        Assert.DoesNotContain("Plugin lists", texts);
        Assert.Empty(window.Visible<TextBox>());

        window.Click(window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("PluginListsButton")!);
        Assert.True(registry.ShowsLists);
        var lists = window.FindControl<Avalonia.Controls.Primitives.Popup>("PluginListsPopup")!.Child!;
        List<string?> Shown() => [.. lists.Visible<TextBlock>().Select(text => text.Text)];
        Button Link(string content) => lists.Visible<Button>().Single(button => button.Content as string == content);

        texts = Shown();
        Picture(window, "lists-closed");
        Assert.Contains("Plugin lists", texts);
        Assert.Contains("Meerkat plugin list", texts);
        Assert.Contains("dominique-boerner.github.io/meerkat/registry/PluginList.xml", texts);
        Assert.Contains("Add list", texts);
        Assert.DoesNotContain("not reviewed", texts);
        Assert.Empty(lists.Visible<TextBox>());
        Assert.DoesNotContain("Remove", lists.Visible<Button>().Select(button => button.Content as string));

        // The field is there once it is asked for, with the cursor in it.
        Headless.Click(window, window.FindControl<Button>("StartAddPluginList")!);
        Headless.Settle(window);
        var field = Assert.Single(lists.Visible<TextBox>());
        Assert.True(field.IsFocused);
        Assert.Contains("Plugins from your own lists are not reviewed by Meerkat. Only add lists you trust.", Shown());
        Assert.False(window.FindControl<Button>("AddPluginList")!.IsEffectivelyEnabled);
        Picture(window, "lists-open");

        field.Text = "git.acme.example";
        Headless.Settle(window);
        Assert.Contains("The address of a list starts with https://.", Shown());
        Assert.False(window.FindControl<Button>("AddPluginList")!.IsEffectivelyEnabled);

        field.Text = "https://git.acme.example/plugins/PluginList.xml";
        Headless.Settle(window);
        texts = Shown();
        Picture(window, "lists-found");
        Assert.Contains("git.acme.example", texts);
        Assert.Contains("· 2 plugins", texts);
        Assert.DoesNotContain("The address of a list starts with https://.", texts);
        Assert.True(window.FindControl<Button>("AddPluginList")!.IsEffectivelyEnabled);
        Assert.Empty(chosen);

        // Enter adds what was found.
        window.Press(Key.Enter);
        Headless.Settle(window);

        texts = Shown();
        Picture(window, "lists-added");
        Assert.Equal(["https://git.acme.example/plugins/PluginList.xml"], Assert.Single(chosen).Further);
        Assert.Contains("git.acme.example/plugins/PluginList.xml · 2 plugins", texts);
        Assert.Contains("not reviewed", texts);
        Assert.Contains("just now", texts);
        Assert.Contains("Add list", texts);
        Assert.Empty(lists.Visible<TextBox>());
        Assert.Contains("from 2 lists", Texts(window));
        Assert.Contains("by Acme · from git.acme.example", Texts(window));

        // A list is switched off where it stands, and one that was added can go again.
        Headless.Click(window, lists.Visible<CheckBox>().First());
        Assert.False(chosen[^1].UsePublic);
        Assert.Contains("from git.acme.example", Texts(window));

        Headless.Click(window, Link("Remove"));
        Headless.Settle(window);

        Assert.Empty(chosen[^1].Further);
        Assert.DoesNotContain("not reviewed", Shown());
        Assert.Contains("from no list", Texts(window));
        window.Close();
    });

    [Fact]
    public Task PluginsPage_AsksForAToken_WhereAListWantsASignIn() => Headless.Run(() =>
    {
        var source = new ListSource { Token = "glpat-of-the-team" };
        var secrets = new Secrets();
        var registry = new PluginRegistryViewModel(
            source, [], "windows", 2, _ => { }, wait: (_, _) => Task.CompletedTask, tokens: new Meerkat.App.Plugins.PluginListTokens(secrets));
        var (window, viewModel) = Show(registry: registry);
        viewModel.SelectPlugins();
        Headless.Settle(window);
        window.Click(window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("PluginListsButton")!);
        var lists = window.FindControl<Avalonia.Controls.Primitives.Popup>("PluginListsPopup")!.Child!;
        List<string?> Shown() => [.. lists.Visible<TextBlock>().Select(text => text.Text)];
        Button Link(string content) => lists.Visible<Button>().Single(button => button.Content as string == content);

        // The list of Meerkat is read by everybody, so nothing about a token stands in its row.
        Assert.DoesNotContain("Add token", lists.Visible<Button>().Select(button => button.Content as string));

        // There is one field until the address answered as one does that wants a sign-in.
        Headless.Click(window, window.FindControl<Button>("StartAddPluginList")!);
        Headless.Settle(window);
        var field = Assert.Single(lists.Visible<TextBox>());
        field.Text = "https://git.acme.example/api/v4/projects/7/repository/files/PluginList.xml/raw?ref=main";
        Headless.Settle(window);

        Picture(window, "lists-sign-in");
        Assert.Contains(
            "No plugin list at this address · the server answered 404 Not Found. If the list needs a sign-in, enter an access token for git.acme.example.",
            Shown());
        var token = window.FindControl<TextBox>("NewPluginListToken")!;
        Assert.True(token.IsEffectivelyVisible);
        Assert.Equal('●', token.PasswordChar);
        Assert.False(window.FindControl<Button>("AddPluginList")!.IsEffectivelyEnabled);

        token.Text = "glpat-of-the-team";
        Headless.Settle(window);
        Assert.Contains("· 2 plugins", Shown());
        Headless.Click(window, window.FindControl<Button>("AddPluginList")!);
        Headless.Settle(window);

        Picture(window, "lists-signed-in");
        var texts = Shown();
        Assert.Contains("signs in", texts);
        Assert.DoesNotContain("glpat-of-the-team", texts);
        Assert.Empty(lists.Visible<TextBox>());
        Assert.True(registry.Lists[1].HasToken);

        // The token is changed where the list stands, in a field that does not show the one that is kept.
        Headless.Click(window, Link("Change token"));
        Headless.Settle(window);
        Picture(window, "lists-token");
        var change = Assert.Single(lists.Visible<TextBox>());
        Assert.True(string.IsNullOrEmpty(change.Text));
        Assert.Equal('●', change.PasswordChar);
        Assert.Contains("Sent to git.acme.example only. Save it empty to read the list without a token.", Shown());

        Headless.Click(window, Link("Save"));
        Headless.Settle(window);

        Assert.False(registry.Lists[1].HasToken);
        Assert.DoesNotContain("signs in", Shown());
        Assert.Empty(lists.Visible<TextBox>());
        _ = Link("Add token");
        window.Close();
    });

    [Fact]
    public Task PluginsPage_KeepsTheListsOpen_WhileAFieldIsThere() => Headless.Run(() =>
    {
        var registry = new PluginRegistryViewModel(
            new ListSource(), [], "windows", 2, _ => { }, wait: (_, _) => Task.CompletedTask, tokens: new Meerkat.App.Plugins.PluginListTokens(new Secrets()));
        var (window, viewModel) = Show(registry: registry);
        viewModel.SelectPlugins();
        Headless.Settle(window);
        var button = window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("PluginListsButton")!;
        var popup = window.FindControl<Avalonia.Controls.Primitives.Popup>("PluginListsPopup")!;
        var elsewhere = new Point(40, window.Bounds.Height - 60);

        // With nothing to type into, a click elsewhere closes the lists.
        window.Click(button);
        Assert.True(popup.IsOpen);
        Assert.True(popup.IsLightDismissEnabled);
        window.ClickAt(elsewhere);
        Headless.Settle(window);
        Assert.False(registry.ShowsLists);

        // An address or a token is copied from another window: a click there leaves the field and what is in it.
        window.Click(button);
        Headless.Click(window, window.FindControl<Button>("StartAddPluginList")!);
        Headless.Settle(window);
        var field = Assert.Single(popup.Child!.Visible<TextBox>());
        field.Text = "https://git.acme.example/plugins/";
        Assert.False(popup.IsLightDismissEnabled);

        window.ClickAt(elsewhere);
        Headless.Settle(window);

        Assert.True(popup.IsOpen);
        Assert.True(registry.IsAdding);
        Assert.Equal("https://git.acme.example/plugins/", registry.NewList);

        // Cancel takes the field away, and the lists close on a click elsewhere again.
        registry.CancelAddCommand.Execute(null);
        Headless.Settle(window);
        Assert.True(popup.IsLightDismissEnabled);
        window.ClickAt(elsewhere);
        Headless.Settle(window);
        Assert.False(registry.ShowsLists);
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
        Assert.Contains("Changes are applied immediately", Texts(window));
        Assert.False(window.FindControl<Button>("OpenPluginsFolder")!.IsEffectivelyVisible);

        viewModel.SelectPlugins();
        Headless.Settle(window);

        // Nobody is asked for the list by opening the page.
        Assert.Equal(0, source.Asked);
        var texts = Texts(window);
        Assert.Contains("Add new widgets or extend the built-in ones.", texts);
        Assert.Contains("INSTALLED", texts);
        Assert.Contains("No plugin is installed.", texts);
        Assert.Contains("AVAILABLE", texts);
        Assert.Contains("from Meerkat plugin list", texts);
        Assert.Contains("· not read yet", texts);
        Assert.Contains("Plugins run with your permissions. Only install plugins you trust.", texts);
        Assert.DoesNotContain("Changes are applied immediately", texts);
        Assert.DoesNotContain("Deploys", texts);
        Assert.DoesNotContain("HOTKEYS", texts);
        Assert.True(window.FindControl<Button>("OpenPluginsFolder")!.IsEffectivelyVisible);
        Assert.Empty(window.Visible<TextBox>());

        window.Click(window.FindControl<Button>("LoadPluginList")!);
        Headless.Settle(window);

        Assert.Equal(1, source.Asked);
        texts = Texts(window);
        Picture(window, "available");
        Assert.Contains("· updated just now", texts);
        Assert.Contains("Reload", texts);
        Assert.Contains("Deploys", texts);
        Assert.Contains("by Acme", texts);
        Assert.Contains("Says which version runs where.", texts);
        Assert.Contains("Windows · Linux", texts);
        Assert.Contains("Installed", texts);
        Assert.Contains("Printer", texts);
        Assert.Contains("Runs on Linux only.", texts);

        // Two to a row.
        var repositories = window.Visible<Button>().Where(button => button.Content as string == "Repository").ToList();
        Assert.Equal(2, repositories.Count);
        Assert.Equal(Top(repositories[0], window), Top(repositories[1], window), 1.0);
        Assert.True(Left(repositories[0], window) < Left(repositories[1], window));

        window.Click(repositories[0]);
        Assert.Equal([new Uri("https://example.org/acme/deploys")], opened);

        // The search leaves the cards that have what was typed.
        var search = window.FindControl<TextBox>("PluginSearch")!;
        search.Focus();
        Headless.Settle(window);
        window.Type("printer");

        texts = Texts(window);
        Assert.Contains("Printer", texts);
        Assert.DoesNotContain("Deploys", texts);
        Assert.Single(window.Visible<Button>(), button => button.Content as string == "Repository");

        window.Type(" nowhere");
        Assert.Contains("Nothing on the list matches.", Texts(window));
        window.Close();
    });

    [Fact]
    public Task PluginsPage_ShowsWhatIsInstalled_WhereNoRegistryWasHandedOver() => Headless.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("meerkat-settings-").FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "Acme.Deploys")).FullName;
        File.WriteAllText(
            Path.Combine(folder, "Acme.Deploys.xml"),
            "<Plugin xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\"><Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author>" +
            "<Description>Says which version runs where.</Description><Repository>https://example.org/acme/deploys</Repository></Plugin>");
        Directory.CreateDirectory(Path.Combine(root, "Zeta.Silent"));
        var actions = new List<object>();
        var plugins = new Meerkat.App.Plugins.PluginCatalog([root]).Plugins
            .Select(plugin => new PluginViewModel(plugin)
            {
                ShowSettings = plugin.Name == "Acme.Deploys" ? () => actions.Add("settings") : null,
                OpenFolder = actions.Add,
                OpenUrl = actions.Add,
                ShowLog = () => actions.Add("log"),
            })
            .ToList();
        var (window, viewModel) = Show(plugins: plugins);

        viewModel.SelectPlugins();
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("INSTALLED", texts);
        Assert.Contains("2", texts);
        Assert.DoesNotContain("No plugin is installed.", texts);
        Assert.DoesNotContain("AVAILABLE", texts);
        Assert.False(window.FindControl<Button>("LoadPluginList")!.IsEffectivelyVisible);

        // The one that says what it is, and the one that is only a folder.
        Assert.Contains("Deploys", texts);
        Picture(window, "installed");
        Assert.Contains("Acme.Deploys · by Acme", texts);
        Assert.Contains("Says which version runs where.", texts);
        Assert.Contains("Zeta.Silent", texts);
        Assert.Equal(2, texts.Count(text => text == "Not loaded"));

        window.Click(window.ButtonWith("Settings"));
        window.Click(window.Visible<Button>().First(button => button.Content as string == "Open folder"));
        window.Click(window.ButtonWith("Repository"));
        window.Click(window.Visible<Button>().First(button => button.Content as string == "Show log"));

        Assert.Equal(["settings", folder, new Uri("https://example.org/acme/deploys"), "log"], actions);
        window.Close();
    });

    [Fact]
    public Task Navigation_SetsTheWidgetsApart_AndSaysWhichIsFromAPlugin() => Headless.Run(() =>
    {
        var (window, viewModel) = Show(fromPlugin: true);

        Assert.Equal(["General", "Machines", "Plugins", "About", "Notes"], viewModel.NavigationItems.Select(item => item.Title));
        Assert.Equal([false, false, false, false, true], viewModel.NavigationItems.Select(item => item.StartsGroup));
        Assert.Contains("plugin", Texts(window));
        window.Close();
    });

    [Fact]
    public Task Navigation_HasNoMark_ForAWidgetOfMeerkat() => Headless.Run(() =>
    {
        var (window, _) = Show();

        Assert.DoesNotContain("plugin", Texts(window));
        window.Close();
    });

    [Fact]
    public Task AboutPage_SaysWhichVersionRuns_AndHowUpdatesAreLookedFor() => Headless.Run(() =>
    {
        var opened = new List<Uri>();
        var (window, viewModel) = Show(openUrl: opened.Add);

        // The page of the shell has nothing about updates any more: they have a page of their own.
        Assert.DoesNotContain("UPDATES", Texts(window));
        Assert.DoesNotContain(window.Visible<Avalonia.Controls.Shapes.Ellipse>(), dot => dot.Classes.Contains("update"));

        viewModel.SelectAbout();
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("About", texts);
        Assert.Contains("Meerkat is up to date", texts);
        Assert.Contains("Installed: 1.0.0 · Channel: Stable", texts);
        Assert.Contains("UPDATES", texts);
        Assert.Contains("Channel", texts);
        Assert.DoesNotContain("HOTKEYS", texts);
        Assert.False(window.FindControl<StackPanel>("ReleaseNotes")!.IsEffectivelyVisible);
        Assert.NotNull(window.ButtonWith("Check now"));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string is "Download" or "Restart and install");
        Picture(window, "about");

        // What is chosen here is stored like everything else.
        Assert.True(_updates.Settings.Current.Updates.DownloadInBackground);
        window.Click(window.Visible<CheckBox>().Single(box => box.Content as string == "Download in the background"));
        Assert.False(_updates.Settings.Current.Updates.DownloadInBackground);

        window.Click(window.ButtonWith("Repository on GitHub"));
        window.Click(window.ButtonWith("Changelog"));
        Assert.Equal(
            [new Uri("https://github.com/dominique-boerner/meerkat"), new Uri("https://github.com/dominique-boerner/meerkat/blob/main/CHANGELOG.md")],
            opened);
        window.Close();
    });

    [Fact]
    public Task AboutPage_OffersANewerVersion_AndItsEntryIsMarked() => Headless.Run(async () =>
    {
        _updates.Settings.Current.Updates.DownloadInBackground = false;
        _updates.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0", "## New\n* Faster polling\n");
        var (window, viewModel) = Show();

        await _updates.Service.CheckAsync(userInitiated: false);
        Headless.Settle(window);

        // The dot is on the entry of the page that offers the update, whichever page is open.
        Assert.Single(window.Visible<Avalonia.Controls.Shapes.Ellipse>(), dot => dot.Classes.Contains("update"));

        viewModel.SelectAbout();
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("Version 1.1.0 is available", texts);
        Assert.Contains("What's new in 1.1.0", texts);
        Assert.Contains(texts, text => text?.Contains("Faster polling", StringComparison.Ordinal) == true);
        Assert.NotNull(window.ButtonWith("Download"));
        Assert.NotNull(window.ButtonWith("Full release notes"));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string is "Check now" or "Restart and install");
        Picture(window, "about-update");

        window.Click(window.ButtonWith("Download"));
        await WaitFor(() => _updates.ViewModel.IsReady);
        Headless.Settle(window);

        texts = Texts(window);
        Assert.Contains("Version 1.1.0 is ready to install", texts);
        Assert.NotNull(window.ButtonWith("Restart and install"));
        Assert.NotNull(window.ButtonWith("Install on exit"));
        Picture(window, "about-ready");

        window.Click(window.ButtonWith("Install on exit"));
        Headless.Settle(window);

        Assert.Contains("Will be installed when Meerkat exits.", Texts(window));
        window.Close();
    });

    [Fact]
    public Task AboutPage_OffersNothingToChoose_WhereMeerkatCannotUpdateItself() => Headless.Run(() =>
    {
        using var unsupported = new UpdateTestContext(isSupported: false);
        var (window, viewModel) = Show(updates: unsupported, openUrl: _ => { });

        viewModel.SelectAbout();
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("Updates are unavailable in this build", texts);
        Assert.Contains("Installed: 1.0.0 · Channel: Stable", texts);
        Assert.DoesNotContain("UPDATES", texts);
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Check now");
        Assert.NotNull(window.ButtonWith("Changelog"));
        Picture(window, "about-unsupported");
        window.Close();
    });

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(25);
            Headless.Settle();
        }

        Assert.True(condition());
    }

    [Fact]
    public Task APlugin_IsSwitchedOffAndRemoved_ForTheNextStart() => Headless.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("meerkat-settings-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "Acme.Deploys"));
        var noted = new List<string>();
        var plugin = new PluginViewModel(Assert.Single(new Meerkat.App.Plugins.PluginCatalog([root]).Plugins))
        {
            SetEnabled = enabled => noted.Add(enabled ? "on" : "off"),
            SetRemoval = pending => noted.Add(pending ? "remove" : "keep"),
        };
        var restarts = 0;
        var (window, viewModel) = Show(plugins: [plugin], restart: () => restarts++);
        viewModel.SelectPlugins();
        Headless.Settle(window);
        var banner = window.FindControl<Border>("PluginRestart")!;
        Assert.False(banner.IsEffectivelyVisible);

        // The switch says what happens at the next start, and the page offers to restart.
        window.Click(window.Visible<Avalonia.Controls.Primitives.ToggleButton>().Single());

        Assert.Equal(["off"], noted);
        Assert.Contains("Is switched off when Meerkat restarts.", Texts(window));
        Assert.True(banner.IsEffectivelyVisible);
        window.Click(window.ButtonWith("Restart now"));
        Assert.Equal(1, restarts);

        // Removing asks first.
        window.Click(window.ButtonWith("Remove …"));
        Assert.Contains(plugin.RemovalQuestion, Texts(window));
        Picture(window, "remove");
        window.Click(window.ButtonWith("Cancel"));
        Assert.DoesNotContain(plugin.RemovalQuestion, Texts(window));
        Assert.Equal(["off"], noted);

        window.Click(window.ButtonWith("Remove …"));
        window.Click(window.ButtonWith("Remove"));

        Assert.Equal(["off", "remove"], noted);
        Assert.Contains("Is removed when Meerkat restarts.", Texts(window));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Remove …");
        Picture(window, "pending");

        window.Click(window.ButtonWith("Keep it"));

        Assert.Equal(["off", "remove", "keep"], noted);
        Assert.NotNull(window.ButtonWith("Remove …"));
        window.Close();
    });

    [Fact]
    public Task APlugin_IsInstalledFromTheList_AfterTheQuestion() => Headless.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("meerkat-settings-").FullName;
        using var zipped = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(zipped, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("Acme.Deploys.dll").Open());
            writer.Write("assembly");
        }

        var zip = zipped.ToArray();
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(zip));
        var installer = new Meerkat.App.Plugins.PluginInstaller(new Download(zip), Path.Combine(root, "plugins-waiting"));
        var source = new ListSource { Download = $"<Version>1.4.0</Version><Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>{hash}</Sha256></Download>" };
        var restarts = 0;
        var (window, viewModel) = Show(
            registry: new PluginRegistryViewModel(source, [], "windows", 2, _ => { }, installer: installer),
            restart: () => restarts++);
        viewModel.SelectPlugins();
        Headless.Settle(window);
        window.Click(window.FindControl<Button>("LoadPluginList")!);
        Headless.Settle(window);

        // Only the entry that names what to fetch, and fits, offers it.
        Assert.Contains("1.4.0", Texts(window));
        var install = Assert.Single(window.Visible<Button>(), button => button.Content as string == "Install");

        window.Click(install);
        Headless.Settle(window);

        Assert.Contains(Texts(window), text => text?.StartsWith("Install Deploys 1.4.0 from example.org?", StringComparison.Ordinal) == true);
        Assert.Empty(installer.Staged());
        Picture(window, "install");

        // The button of the question, which now is the only one that says Install.
        window.Click(window.ButtonWith("Install"));
        Headless.Settle(window);

        Assert.Equal(["Acme.Deploys"], installer.Staged());
        Assert.Contains("Is installed when Meerkat restarts.", Texts(window));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Install");
        Assert.True(window.FindControl<Border>("PluginRestart")!.IsEffectivelyVisible);
        Picture(window, "staged");

        window.Click(window.ButtonWith("Restart now"));
        Assert.Equal(1, restarts);

        window.Click(window.ButtonWith("Undo"));
        Headless.Settle(window);

        Assert.Empty(installer.Staged());
        Assert.False(window.FindControl<Border>("PluginRestart")!.IsEffectivelyVisible);
        Assert.NotNull(window.ButtonWith("Install"));
        window.Close();
    });

    [Fact]
    public Task Window_IsResizedByItsEdges_AndSaysWhenTheSizeIsToBeKept() => Headless.Run(() =>
    {
        var (window, _) = Show();
        var committed = new List<(double, double)>();
        window.SizeCommitted += (_, _) => committed.Add((window.Width, window.Height));
        Assert.Equal((820, 560), (window.Width, window.Height));

        // The corner changes both, an edge only what it is the edge of.
        Drag(window, "ResizeCorner", 100, 60);
        Assert.Equal((920, 620), (window.Width, window.Height));

        Drag(window, "ResizeRight", 50, 40);
        Assert.Equal((970, 620), (window.Width, window.Height));

        Drag(window, "ResizeBottom", 50, 40);
        Assert.Equal((970, 660), (window.Width, window.Height));
        Picture(window, "resized");

        // Not smaller than its pages need.
        Drag(window, "ResizeCorner", -600, -600);
        Assert.Equal((820, 560), (window.Width, window.Height));

        // Told once per drag, when it ends.
        Assert.Equal([(920, 620), (970, 620), (970, 660), (820, 560)], committed);

        // What is restored keeps to the same limits: not smaller, and not larger than the screen.
        window.Restore(100, 700);
        Assert.Equal((820, 700), (window.Width, window.Height));
        window.Restore(100_000, 100_000);
        var screen = window.Screens.ScreenFromWindow(window)!;
        Assert.Equal(screen.WorkingArea.Size.ToSize(screen.Scaling), new Size(window.Width, window.Height));
        Assert.Equal(4, committed.Count);
        window.Close();
    });

    private static void Drag(Window window, string grip, double x, double y)
    {
        Headless.Settle(window);
        var from = window.Middle(window.FindControl<Border>(grip)!);
        var to = from + new Point(x, y);
        window.MouseMove(from, RawInputModifiers.None);
        window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(to, RawInputModifiers.None);
        window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle(window);
    }

    private sealed class Download(byte[] zip) : Meerkat.App.Plugins.IPluginDownloadSource
    {
        public Task<byte[]> ReadAsync(Uri url, string? token, CancellationToken cancellationToken) => Task.FromResult(zip);
    }

    private static double Top(Control control, Window window) => control.TranslatePoint(default, window)!.Value.Y;

    private static double Left(Control control, Window window) => control.TranslatePoint(default, window)!.Value.X;

    private (SettingsWindow Window, SettingsViewModel ViewModel) Show(
        Func<IDisposable>? suspendHotkeys = null,
        PluginRegistryViewModel? registry = null,
        IReadOnlyList<PluginViewModel>? plugins = null,
        bool fromPlugin = false,
        Action? restart = null,
        UpdateTestContext? updates = null,
        Action<Uri>? openUrl = null,
        bool canHideFromScreenCapture = true,
        bool canSwitchOffStatusBar = true)
    {
        updates ??= _updates;
        var store = new FakeStore();
        var machines = new MachinesPageViewModel(new MachineRegistry(store, store), new FakeSshClient(), ["build"]);
        var notes = new WidgetPageViewModel("notes", "Notes", isEnabled: true, new TextBlock { Text = "page of the notes" }) { IsFromPlugin = fromPlugin };
        var viewModel = new SettingsViewModel(
            updates.Settings,
            [new MonitorOption(null, "Primary monitor")],
            [notes],
            updates.ViewModel,
            machines,
            [new WidgetHotkeyViewModel("notes/quick-note", "Quick note", "Notes", "Ctrl+Alt+N", "notes")],
            plugins: plugins,
            canHideFromScreenCapture: canHideFromScreenCapture,
            canSwitchOffStatusBar: canSwitchOffStatusBar)
        {
            SuspendHotkeys = suspendHotkeys,
            Registry = registry,
            RestartApplication = restart,
            OpenUrl = openUrl,
        };
        var window = new SettingsWindow { DataContext = viewModel };
        window.Show();
        Headless.Settle(window);
        Picture(window, "general");
        return (window, viewModel);
    }

    // Set MEERKAT_PICTURES to a folder to see what the tests see.
    private static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            Headless.Settle(window);
            using var file = File.Create(Path.Combine(folder, $"settings-{name}-{Guid.NewGuid().ToString("N")[..6]}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private static List<string?> Texts(Window window) => [.. window.Visible<TextBlock>().Select(text => text.Text)];

    private sealed class Resume(Action resume) : IDisposable
    {
        public void Dispose() => resume();
    }

    /// <summary>Keeps what it is given, as the secret store of a system does.</summary>
    private sealed class Secrets : Meerkat.Abstractions.IWidgetSecretStore
    {
        private readonly Dictionary<string, string> _kept = [];

        public string? Read(string key) => _kept.GetValueOrDefault(key);

        public void Write(string key, string secret) => _kept[key] = secret;

        public void Delete(string key) => _kept.Remove(key);
    }

    private sealed class ListSource : Meerkat.App.Plugins.IPluginListSource
    {
        public int Asked { get; private set; }

        /// <summary>What the first entry says on top: its version and what to fetch.</summary>
        public string Download { get; init; } = string.Empty;

        /// <summary>The token a list that was added is read with; null where it is read by everybody.</summary>
        public string? Token { get; init; }

        public Task<string> ReadAsync(Uri address, string? token, CancellationToken cancellationToken)
        {
            Asked++;
            if (address != Meerkat.App.Plugins.PluginList.Address && token != Token)
            {
                return Task.FromException<string>(new System.Net.Http.HttpRequestException("Not found.", null, System.Net.HttpStatusCode.NotFound));
            }

            return Task.FromResult(
                "<Plugins xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\">" +
                "<Plugin><Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says which version runs where.</Description>" +
                "<Repository>https://example.org/acme/deploys</Repository><Platforms><Platform>windows</Platform><Platform>linux</Platform></Platforms><Contracts>2</Contracts>" + Download + "</Plugin>" +
                "<Plugin><Id>Home.Printer</Id><Name>Printer</Name><Author>Somebody</Author><Description>Watches a printer.</Description>" +
                "<Repository>https://example.org/home/printer</Repository><Platforms><Platform>linux</Platform></Platforms><Contracts>2</Contracts></Plugin>" +
                "</Plugins>");
        }
    }
}

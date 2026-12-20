using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.App.Accounts;
using Meerkat.App.Overlay;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.Platform;
using Meerkat.Ssh;
using Meerkat.Tests.App;
using Meerkat.Tests.Server;
using Meerkat.Widgets.Docker;
using Meerkat.Widgets.Docker.Settings;
using Meerkat.Widgets.Docker.Views;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using GitProviders = Meerkat.Widgets.Git.Providers;
using GitSettings = Meerkat.Widgets.Git.Settings;
using NotesSettings = Meerkat.Widgets.Notes.Settings;
using ServerSettings = Meerkat.Widgets.Server.Settings;
using ServicesSettings = Meerkat.Widgets.Services.Settings;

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
        Assert.Contains("General", texts);
        Assert.Contains("How Meerkat starts and stays out of your way.", texts);
        Assert.Contains("Monitor", texts);
        Assert.DoesNotContain("page of the notes", texts);
        Assert.False(window.FindControl<ToggleButton>("WidgetSwitch")!.IsEffectivelyVisible);

        // The bar that scrolls a page has room enough to take hold of with the pointer, looks thin, and grows under it.
        var scrollBar = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.FindControl<ScrollViewer>("PageScroll")!).OfType<ScrollBar>().First(bar => bar.Orientation == Avalonia.Layout.Orientation.Vertical);
        Assert.Equal(12, scrollBar.Width);
        viewModel.GeneralAdvanced.IsOpen = true;
        window.Height = window.MinHeight;
        Headless.Settle(window);
        Assert.True(scrollBar.IsEffectivelyVisible);
        var thumb = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(scrollBar).OfType<Thumb>().Single();
        Assert.Equal(8, thumb.Bounds.Width);

        // It stands clear of the edge the window is resized by: a press anywhere on it is the bar's.
        Assert.Equal(5, window.FindControl<Border>("ResizeRight")!.Width);
        Assert.Equal(5, scrollBar.Margin.Right);
        Picture(window, "scroll-thin");
        window.MouseMove(scrollBar.TranslatePoint(new Point(11, scrollBar.Bounds.Height / 2), window)!.Value, RawInputModifiers.None);
        Headless.Settle(window);
        Assert.True(scrollBar.IsPointerOver);

        // It grows softly: on its way it is between thin and wide.
        Assert.IsType<Avalonia.Animation.ThicknessTransition>(Assert.Single(thumb.Transitions!));
        var grown = DateTime.UtcNow.AddSeconds(5);
        while (thumb.Bounds.Width < 12 && DateTime.UtcNow < grown)
        {
            Thread.Sleep(20);
            Headless.Settle();
            Headless.Settle(window);
        }

        Assert.Equal(12, thumb.Bounds.Width);
        Picture(window, "scroll-wide");
        window.MouseMove(new Point(400, 150), RawInputModifiers.None);
        viewModel.GeneralAdvanced.IsOpen = false;
        window.Height = 560;
        Headless.Settle(window);

        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        texts = Texts(window);
        Assert.Contains("page of the notes", texts);
        Assert.DoesNotContain("Monitor", texts);
        Assert.False(window.FindControl<TextBlock>("PageSubtitle")!.IsEffectivelyVisible);

        // Every widget can have its page in full screen; Notes does not ask for it.
        Assert.Contains("IN THE PANEL", texts);
        var fullScreen = window.All<ToggleButton>().Single(toggle => toggle.Name == "FullScreen" && toggle.IsEffectivelyVisible);
        Assert.False(fullScreen.IsChecked);
        fullScreen.BringIntoView();
        Headless.Settle(window);
        window.Click(fullScreen);
        Assert.Equal(new Dictionary<string, bool> { ["notes"] = true }, _updates.Settings.Current.WidgetFullScreen);
        Assert.Contains(window.Visible<Ellipse>(), dot => dot.Classes.Contains("changed"));

        // A widget is switched on and off at the head of its page.
        window.Click(window.FindControl<ToggleButton>("WidgetSwitch")!);

        Assert.Equal(["notes"], _updates.Settings.Current.DisabledWidgets);
        texts = Texts(window);
        Assert.DoesNotContain("page of the notes", texts);
        Assert.Contains("The widget is switched off. Its settings are kept and return when you switch it on.", texts);
        Picture(window, "widget-off");
        window.Close();
    });

    [Fact]
    public Task GeneralPage_OffersToKeepMeerkatInFront_WhichItIsUntilSwitchedOff() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();
        var applied = 0;
        viewModel.Applied += (_, _) => applied++;
        var front = window.FindControl<ToggleButton>("AlwaysOnTop")!;
        Assert.Contains("Keep Meerkat in front", Texts(window));
        Assert.True(front.IsChecked);

        window.Click(front);

        Assert.False(_updates.Settings.Current.AlwaysOnTop);
        Assert.Equal(1, applied);
        window.Close();
    });

    [Fact]
    public Task GeneralPage_OffersToHideMeerkatFromScreenCapture_WhereThatCanBeDone() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();
        var applied = 0;
        viewModel.Applied += (_, _) => applied++;
        var hide = window.FindControl<ToggleButton>("HideFromScreenCapture")!;
        Assert.Contains("Hide Meerkat from screen sharing", Texts(window));
        Assert.False(hide.IsChecked);

        window.Click(hide);

        Assert.True(_updates.Settings.Current.HideFromScreenCapture);
        Assert.Equal(1, applied);
        window.Close();

        // A system that cannot leave a window out of what is captured is not offered the choice.
        (window, _) = Show(canHideFromScreenCapture: false);
        Assert.False(IsShown(window, "HideFromScreenCapture"));
        Assert.DoesNotContain("Hide Meerkat from screen sharing", Texts(window));
        window.Close();
    });

    [Fact]
    public Task GeneralPage_OffersToSwitchTheStatusBarOff_WhereNotificationsCanStandIn() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();
        var applied = 0;
        viewModel.Applied += (_, _) => applied++;

        // Few change it, so it is folded away until it is asked for.
        Assert.False(IsShown(window, "ShowStatusBar"));
        window.Click(window.FindControl<ToggleButton>("GeneralAdvanced")!);
        Assert.True(IsShown(window, "ShowStatusBar"));
        var bar = window.FindControl<ToggleButton>("ShowStatusBar")!;
        // With the looks above them the advanced settings start lower; what is clicked has to be in view.
        bar.BringIntoView();
        Headless.Settle(window);
        Assert.True(bar.IsChecked);

        window.Click(bar);

        Assert.False(_updates.Settings.Current.ShowStatusBar);
        Assert.Equal(1, applied);
        window.Close();

        // Without notifications nothing would tell what goes wrong, so the bar is not to be switched off.
        (window, viewModel) = Show(canSwitchOffStatusBar: false);
        window.Click(window.FindControl<ToggleButton>("GeneralAdvanced")!);
        Assert.False(IsShown(window, "ShowStatusBar"));
        Assert.Contains("Bar opacity", Texts(window));
        Assert.Contains("(4)", Texts(window));

        // What the file says is kept for a session that has them again.
        viewModel.Opacity = 0.5;
        Assert.False(_updates.Settings.Current.ShowStatusBar);
        window.Close();
    });

    [Fact]
    public Task AdvancedSettings_AreFoldedAway_AndSayWhatWasChangedInThem() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();
        var fold = window.FindControl<ToggleButton>("GeneralAdvanced")!;

        var texts = Texts(window);
        Assert.Contains("Advanced settings", texts);
        Assert.Contains("(5)", texts);
        Assert.DoesNotContain("Bar opacity", texts);
        Assert.DoesNotContain(texts, text => text?.EndsWith(" changed", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(window.Visible<Ellipse>(), dot => dot.Classes.Contains("changed"));

        // What is out of sight was still changed, so the fold says so while it is closed.
        viewModel.Opacity = 0.5;
        Headless.Settle(window);
        Assert.Contains("1 changed", Texts(window));

        window.Click(fold);

        texts = Texts(window);
        Assert.Contains("Bar opacity", texts);
        Assert.Contains("50 %", texts);
        Assert.Contains("Show the status bar", texts);
        Assert.Single(window.Visible<Ellipse>(), dot => dot.Classes.Contains("changed"));
        Picture(window, "advanced");

        // Dark until somebody says otherwise.
        Assert.Contains("APPEARANCE", texts);
        Assert.True(window.FindControl<RadioButton>("LookDark")!.IsChecked);
        var light = window.FindControl<RadioButton>("LookLight")!;
        light.BringIntoView();
        Headless.Settle(window);
        window.Click(light);
        Assert.Equal(Look.Light, _updates.Settings.Current.Look);

        // The bar as it was before it folded, for who wants every source in view.
        Assert.Contains("Always show all sources", texts);
        var allSources = window.FindControl<ToggleButton>("AlwaysShowAllSources")!;
        allSources.BringIntoView();
        Headless.Settle(window);
        window.Click(allSources);
        Assert.True(_updates.Settings.Current.AlwaysShowAllSources);

        // For who wants the bar and the panel right up to the edge of the screen.
        Assert.Contains("Keep a distance from the screen edges", texts);
        var edges = window.FindControl<ToggleButton>("KeepDistanceFromScreenEdges")!;
        edges.BringIntoView();
        Headless.Settle(window);
        Assert.True(edges.IsChecked);
        window.Click(edges);
        Assert.False(_updates.Settings.Current.KeepDistanceFromScreenEdges);

        // For who wants the panel as high as the screen on every page.
        Assert.Contains("Panel over the full height of the screen", texts);
        var high = window.FindControl<ToggleButton>("PanelFullHeight")!;
        high.BringIntoView();
        Headless.Settle(window);
        Assert.False(high.IsChecked);
        window.Click(high);
        Assert.True(_updates.Settings.Current.PanelFullHeight);

        // Opened, the page may be longer than the window; what is clicked has to be in view.
        var reset = window.FindControl<Button>("ResetGeneral")!;
        reset.BringIntoView();
        Headless.Settle(window);
        window.Click(reset);

        Assert.Equal(0.9, _updates.Settings.Current.Opacity);
        Assert.False(_updates.Settings.Current.AlwaysShowAllSources);
        Assert.True(_updates.Settings.Current.KeepDistanceFromScreenEdges);
        Assert.False(_updates.Settings.Current.PanelFullHeight);
        Assert.DoesNotContain("1 changed", Texts(window));
        Assert.DoesNotContain(window.Visible<Ellipse>(), dot => dot.Classes.Contains("changed"));

        window.Click(fold);
        Assert.DoesNotContain("Bar opacity", Texts(window));
        window.Close();
    });

    [Fact]
    public Task ShortcutsPage_HoldsTheShortcutsOfMeerkatAndOfTheWidgets() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();

        // The page of the shell only names them, and leads to where they are changed.
        Assert.Contains(string.Join("  ·  ", Shown("Ctrl+Alt+M"), Shown("Ctrl+Alt+A"), Shown("Ctrl+Alt+H")), Texts(window));
        Assert.Empty(window.Visible<HotkeyBox>());

        window.Click(window.FindControl<Button>("ChangeShortcuts")!);

        Assert.True(viewModel.IsShortcutsSelected);
        var texts = Texts(window);
        Assert.Contains("Keys that open Meerkat from any window. Click one to change it.", texts);
        Assert.Contains("MEERKAT", texts);
        Assert.Contains("Open or close the panel", texts);
        Assert.Contains("Find action", texts);
        Assert.Contains("Show or hide Meerkat", texts);
        Assert.Contains("FROM WIDGETS", texts);
        Assert.Contains("Quick note", texts);
        Assert.Equal(
            ["Ctrl+Alt+M", "Ctrl+Alt+A", "Ctrl+Alt+H", "Ctrl+Alt+N"],
            window.Visible<HotkeyBox>().Select(box => box.Hotkey));
        Assert.False(window.FindControl<Border>("HotkeyWarning")!.IsEffectivelyVisible);
        Assert.False(window.FindControl<Border>("NotStored")!.IsEffectivelyVisible);
        Picture(window, "shortcuts");

        // What cannot be stored is said above the page, and gone once it can.
        viewModel.ActionSearchHotkey = "Ctrl+Alt+M";
        Headless.Settle(window);
        Assert.True(window.FindControl<Border>("NotStored")!.IsEffectivelyVisible);
        Assert.Contains("Not stored: every hotkey needs its own combination.", Texts(window));
        Picture(window, "not-stored");

        viewModel.ActionSearchHotkey = "Ctrl+Alt+A";
        Headless.Settle(window);
        Assert.False(window.FindControl<Border>("NotStored")!.IsEffectivelyVisible);

        // A widget that is switched off answers no shortcut, so there is none to set.
        viewModel.Widgets[0].IsEnabled = false;
        Headless.Settle(window);
        Assert.DoesNotContain("Quick note", Texts(window));
        Assert.Equal(3, window.Visible<HotkeyBox>().Count());
        window.Close();
    });

    [Fact]
    public Task ShortcutsPage_SaysWhichShortcutGotNoKeys() => Headless.Run(() =>
    {
        const string warning = "Ctrl+Alt+M could not be registered; another application may already be using it.";
        var (window, viewModel) = Show(hotkeyWarning: warning);
        Assert.DoesNotContain(warning, Texts(window));

        viewModel.SelectShortcuts();
        Headless.Settle(window);

        Assert.True(window.FindControl<Border>("HotkeyWarning")!.IsEffectivelyVisible);
        Assert.Contains(warning, Texts(window));
        Picture(window, "shortcuts-warning");
        window.Close();
    });

    [Fact]
    public Task Navigation_LeadsToTheFileOfTheSettings_AndSaysHowManyMachinesThereAre() => Headless.Run(() =>
    {
        var opened = 0;
        var (window, viewModel) = Show(openSettingsFile: () => opened++);
        Assert.DoesNotContain(window.Visible<TextBlock>(), text => text.Classes.Contains("count"));

        window.Click(window.FindControl<Button>("OpenSettingsFile")!);
        Assert.Equal(1, opened);

        viewModel.Machines!.Machines.Add(new SshMachine { Name = "build", Address = "build.example" });
        Headless.Settle(window);

        Assert.Equal("1", Assert.Single(window.Visible<TextBlock>(), text => text.Classes.Contains("count")).Text);

        // A widget says in the list whether it is on.
        var dot = Assert.Single(window.Visible<Ellipse>(), dot => dot.Classes.Contains("widget"));
        Assert.DoesNotContain("off", dot.Classes);
        viewModel.Widgets[0].IsEnabled = false;
        Headless.Settle(window);
        Assert.Contains("off", dot.Classes);
        Picture(window, "navigation");
        window.Close();
    });

    [Fact]
    public Task AccountsPage_EntersSignInDetailsOnce_AndRenewsRenamesAndRemovesThem() => Headless.Run(() =>
    {
        var accounts = new AccountRegistry(new FakeStore(), new Secrets());
        var (window, viewModel) = Show(accounts: accounts);
        Assert.Empty(window.Visible<AccountsView>());

        viewModel.SelectAccounts();
        Headless.Settle(window);

        var page = Assert.Single(window.Visible<AccountsView>());
        var texts = Texts(window);
        Assert.Contains("Sign-in details, entered once. Widgets and plugins only ask which account to use.", texts);
        Assert.Contains("No accounts yet", texts);

        // With no account, the page shows the four kinds by their signs and one button in its middle.
        Assert.Equal(4, page.FindControl<Border>("NoAccounts")!.Visible<AccountKindIcon>().Count());
        Assert.False(IsShown(window, "AddAccount"));

        // The page says where a secret is kept, and that a plugin that is given an account gets its data.
        Assert.Contains("Secrets stay in your system's keyring, never in settings.json. Choosing an account for a plugin gives that plugin its data.", texts);
        Picture(window, "accounts-empty");

        // First the kind, with what each is for.
        window.Click(page.FindControl<Button>("AddFirstAccount")!);
        Assert.True(IsShown(window, "KindChooser"));
        Assert.False(IsShown(window, "NoAccounts"));
        texts = Texts(window);
        Assert.Contains("What do you have?", texts);
        Assert.Contains("App Store Connect (.p8)", texts);
        Picture(window, "accounts-kind");
        window.Click(window.ButtonWith("Next"));

        // Then its fields, and what is wrong below each of them.
        Assert.True(IsShown(window, "NewAccountForm"));
        Assert.Contains("New account · Token", Texts(window));
        window.Click(window.ButtonWith("Add account"));
        texts = Texts(window);
        Assert.Contains("Give the account a name.", texts);
        Assert.Contains("Enter the access token.", texts);
        Picture(window, "accounts-errors");
        page.FindControl<TextBox>("NewNameBox")!.Text = "GitLab Acme, read only";
        var token = page.FindControl<TextBox>("NewSecretBox")!;
        Assert.Equal((char)0x25CF, token.PasswordChar);
        token.Text = "glpat-old";
        Picture(window, "accounts-new");
        window.Click(window.ButtonWith("Add account"));

        var account = Assert.Single(accounts.All());
        Assert.Equal("glpat-old", accounts.ReadToken(account.Id));
        Assert.False(IsShown(window, "NewAccount"));
        Assert.True(IsShown(window, "AddAccount"));
        texts = Texts(window);
        Assert.Contains("GitLab Acme, read only", texts);
        Assert.Contains("Token · stored", texts);
        Assert.DoesNotContain("No accounts yet", texts);
        Assert.DoesNotContain(texts, text => text is not null && text.Contains("glpat"));

        // The navigation says how many there are.
        Assert.Equal("1", Assert.Single(window.Visible<TextBlock>(), text => text.Classes.Contains("count")).Text);

        // Another kind has other fields: a key file is chosen, and its IDs may be left out here.
        window.Click(page.FindControl<Button>("AddAccount")!);
        window.Click(window.Visible<Button>().Single(button => button.DataContext is AccountKindChoice { Kind: AccountKind.KeyFile }));
        window.Click(window.ButtonWith("Next"));
        texts = Texts(window);
        Assert.Contains("New account · Key file", texts);
        Assert.Contains("First ID (optional)", texts);
        Assert.Contains("No file chosen", texts);
        Assert.False(IsShown(window, "NewSecretBox"));
        page.FindControl<TextBox>("NewNameBox")!.Text = "App Store Connect";
        viewModel.Accounts!.SetKeyFile("AuthKey_2X9R4HXF52.p8", "-----BEGIN PRIVATE KEY-----\nMIGT\n-----END PRIVATE KEY-----\n");
        Headless.Settle(window);
        Picture(window, "accounts-key-file");
        window.Click(window.ButtonWith("Add account"));
        Assert.Equal(2, accounts.All().Count);
        Assert.Contains("Key file · file stored", Texts(window));

        // A line stands between two accounts and none below the last, where the card ends.
        var rows = window.Visible<Border>().Where(border => border.Classes.Contains("row")).ToList();
        Assert.Equal([0d, 1d], rows.Select(row => row.BorderThickness.Top));
        Assert.All(rows, row => Assert.Equal(0, row.BorderThickness.Bottom));
        Picture(window, "accounts-two");
        accounts.Remove(accounts.All(AccountKind.KeyFile)[0].Id);
        Headless.Settle(window);

        // Who uses an account stands in its row.
        accounts.Uses([account.Id], "Git");
        Headless.Settle(window);
        Assert.Contains("Token · stored · used by Git", Texts(window));
        Picture(window, "accounts");

        // A token that ran out is renewed in the row of its account, and is the new one for whatever uses it.
        window.Click(window.ButtonWith("Renew"));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Rename");
        Assert.Contains("New token", Texts(window));
        window.Click(window.ButtonWith("Renew"));
        Assert.Contains("Enter the access token.", Texts(window));
        window.Visible<TextBox>().Single(box => box.Name == "RenewBox").Text = "glpat-new";
        Picture(window, "accounts-renew");
        window.Click(window.ButtonWith("Renew"));
        Assert.Equal("glpat-new", accounts.ReadToken(account.Id));
        Assert.NotNull(window.ButtonWith("Rename"));

        // The name turns into its field where it stands.
        window.Click(window.ButtonWith("Rename"));
        var name = window.Visible<TextBox>().Single(box => box.Name == "RenameBox");
        Assert.Equal("GitLab Acme, read only", name.Text);
        Picture(window, "accounts-rename");
        name.Text = "GitLab Acme";
        window.Click(window.ButtonWith("Save"));
        Assert.Equal("GitLab Acme", accounts.Find(account.Id)?.Name);
        Assert.Contains("GitLab Acme", Texts(window));

        // Removing asks first, in the row, and names who loses access.
        window.Click(window.ButtonWith("Remove …"));
        texts = Texts(window);
        Assert.Contains("Remove “GitLab Acme”?", texts);
        Assert.Contains("Git uses it and will lose access until you choose another account.", texts);
        Picture(window, "accounts-remove");
        window.Click(window.ButtonWith("Cancel"));
        Assert.Single(accounts.All());
        window.Click(window.ButtonWith("Remove …"));
        window.Click(window.ButtonWith("Remove"));

        Assert.Empty(accounts.All());
        Assert.Null(accounts.ReadToken(account.Id));
        Assert.Contains("No accounts yet", Texts(window));
        window.Close();
    });

    [Fact]
    public Task AccountsPage_SaysWhenTheKeyringHoldsNoSecretForAnAccount() => Headless.Run(() =>
    {
        var secrets = new Secrets();
        var accounts = new AccountRegistry(new FakeStore(), secrets);
        var account = accounts.Add(new AccountDraft { Name = "Cloudflare Access", Kind = AccountKind.IdAndSecret, Ids = ["8c1e.access"], Secret = "cf-1" }).Account!;
        accounts.Uses([account.Id], "Services");

        // The keyring was emptied, or the settings came from another computer.
        secrets.Delete("account/" + account.Id);
        var (window, viewModel) = Show(accounts: accounts);
        viewModel.SelectAccounts();
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("The secret is no longer in your system's keyring. Services can't sign in.", texts);
        Assert.Contains("ID and secret · ID 8c1e.access · used by Services", texts);
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Renew");
        Picture(window, "accounts-missing");

        // "Enter again" is renewing: the ID stands there already, the secret is asked for.
        window.Click(window.ButtonWith("Enter again …"));
        texts = Texts(window);
        Assert.Contains("New secret", texts);
        Assert.Contains("Stays as it is unless you change it.", texts);
        window.Visible<TextBox>().Single(box => box.Name == "RenewBox").Text = "cf-2";
        window.Click(window.ButtonWith("Renew"));

        texts = Texts(window);
        Assert.Contains("ID and secret · ID 8c1e.access · secret stored · used by Services", texts);
        Assert.DoesNotContain(texts, text => text is not null && text.StartsWith("The secret is no longer", StringComparison.Ordinal));
        Assert.Equal("cf-2", accounts.Read(account.Id)!.Secret);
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
        var texts = Texts(window);
        Assert.Contains("Servers Meerkat connects to over SSH. Docker and Server use them.", texts);
        Assert.Contains("No machines yet.", texts);

        // A machine is a row of the card, and the way to enter another is below the rows.
        viewModel.Machines!.Machines.Add(new SshMachine { Name = "Production", Address = "prod.example.org", User = "deploy" });
        Headless.Settle(window);

        texts = Texts(window);
        Assert.Contains("Production", texts);
        Assert.NotNull(window.ButtonWith("Edit"));
        Picture(window, "machines");

        window.Click(window.FindControl<MachinesView>("Machines")!.FindControl<Button>("AddMachine")!);

        Assert.True(viewModel.Machines.IsFormOpen);
        Assert.Contains("Add machine", Texts(window));
        Picture(window, "machines-form");

        // A new machine is entered below the rows, and the way to add one makes room for it.
        Assert.True(IsShown(window, "MachineName"));
        Assert.False(IsShown(window, "AddMachine"));
        Assert.False(IsShown(window, "RemoveMachine"));
        window.Click(window.ButtonWith("Cancel"));
        Assert.False(IsShown(window, "MachineName"));
        Assert.True(IsShown(window, "AddMachine"));

        // A machine is edited in its own row, which then offers no second way to edit it.
        window.Click(window.ButtonWith("Edit"));

        Assert.True(viewModel.Machines.IsEditing);
        Assert.True(IsShown(window, "MachineName"));
        Assert.True(IsShown(window, "RemoveMachine"));
        Assert.DoesNotContain("Add machine", Texts(window));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Edit");
        Picture(window, "machines-edit");

        window.Click(window.ButtonWith("Cancel"));
        Assert.False(IsShown(window, "MachineName"));
        Assert.NotNull(window.ButtonWith("Edit"));
        window.Close();
    });

    [Fact]
    public Task Escape_ClosesTheWindow_ButNotWhileAHotkeyIsRecorded() => Headless.Run(() =>
    {
        var suspended = 0;
        var (window, viewModel) = Show(() =>
        {
            suspended++;
            return new Resume(() => suspended--);
        });
        var closed = false;
        window.Closed += (_, _) => closed = true;
        viewModel.SelectShortcuts();
        Headless.Settle(window);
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
        Assert.Equal($"{ShortcutGesture.DisplayModifiers(ShortcutModifiers.Control)}…", box.DisplayText);
        window.KeyRelease(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);

        window.Press(Key.J, RawInputModifiers.Control | RawInputModifiers.Alt);
        Assert.False(box.IsRecording);
        Assert.Equal("Ctrl+Alt+J", box.Hotkey);
        Assert.Equal(Shown("Ctrl+Alt+J"), box.DisplayText);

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
    public Task PluginsPage_KeepsPluginsUpToDateOnceThatIsSwitchedOn_AndAsksForEachListThatWasAdded() => Headless.Run(() =>
    {
        const string Team = "https://git.acme.example/plugins/PluginList.xml";
        const string ForThisList = "Keep the plugins from this list up to date";
        var chosen = new List<Meerkat.App.Plugins.PluginListChoice>();
        var registry = new PluginRegistryViewModel(
            new ListSource(),
            [],
            "windows",
            2,
            _ => { },
            choice: new Meerkat.App.Plugins.PluginListChoice(true, [Team]),
            choose: chosen.Add,
            wait: (_, _) => Task.CompletedTask);
        var (window, viewModel) = Show(registry: registry);
        viewModel.SelectPlugins();
        Headless.Settle(window);

        // Off until it is switched on, and the page says what switching it on means.
        var keep = window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("KeepPluginsUpToDate")!;
        Assert.False(keep.IsChecked);
        Assert.Contains("Keep plugins up to date", Texts(window));
        Assert.Contains(Texts(window), text => text?.StartsWith("Off: Meerkat asks no list of plugins unless you press a button.", StringComparison.Ordinal) == true);

        // While it is off, no list is asked whether it takes part.
        window.Click(window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("PluginListsButton")!);
        var lists = window.FindControl<Avalonia.Controls.Primitives.Popup>("PluginListsPopup")!.Child!;
        Assert.DoesNotContain(ForThisList, lists.Visible<CheckBox>().Select(box => box.Content as string));
        registry.ShowsLists = false;
        Headless.Settle(window);

        window.Click(keep);
        Headless.Settle(window);
        Assert.True(chosen[^1].KeepUpToDate);
        Assert.Equal([Meerkat.App.Plugins.PluginList.Address], chosen[^1].ReadByItself());
        Picture(window, "keep-up-to-date");

        // The list of Meerkat takes part as it is; one that was added is asked for, in its row.
        window.Click(window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("PluginListsButton")!);
        Headless.Settle(window);
        var own = Assert.Single(lists.Visible<CheckBox>(), box => box.Content as string == ForThisList);
        Assert.False(own.IsChecked);
        Headless.Click(window, own);
        Headless.Settle(window);

        Assert.Equal([Team], chosen[^1].KeptUpToDate);
        Picture(window, "keep-up-to-date-lists");
        window.Close();
    });

    [Fact]
    public Task PluginsPage_SaysWhereAnUpdateWaitsForTheUser() => Headless.Run(() =>
    {
        var hash = new string('a', 64);
        var registry = new PluginRegistryViewModel(
            new ListSource { Download = $"<Version>1.4.0</Version><Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>{hash}</Sha256></Download>" },
            ["Acme.Deploys"],
            "windows",
            2,
            _ => { },
            versionOf: _ => "0.1.0",
            installer: new Meerkat.App.Plugins.PluginInstaller(new Meerkat.App.Plugins.WebPluginDownloadSource(), Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())),
            isHeld: plugin => plugin.Id == "Acme.Deploys");
        var (window, viewModel) = Show(registry: registry);
        viewModel.SelectPlugins();
        window.Click(window.FindControl<Button>("LoadPluginList")!);
        Headless.Settle(window);

        var held = Assert.Single(registry.Listed, card => card.HeldNote is not null);
        Assert.Contains(held.HeldNote, Texts(window));
        Picture(window, "update-waits");
        window.Close();
    });

    [Fact]
    public Task PluginsPage_AsksForAnAccount_WhereAListWantsASignIn() => Headless.Run(() =>
    {
        var source = new ListSource { Token = "glpat-of-the-team" };
        var settings = new FakeStore();
        var accounts = new AccountRegistry(settings, new Secrets());
        var registry = new PluginRegistryViewModel(
            source, [], "windows", 2, _ => { }, wait: (_, _) => Task.CompletedTask, tokens: new Meerkat.App.Plugins.PluginListTokens(new Secrets(), settings, accounts));
        var (window, viewModel) = Show(registry: registry, accounts: accounts);
        viewModel.SelectPlugins();
        Headless.Settle(window);
        window.Click(window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("PluginListsButton")!);
        var lists = window.FindControl<Avalonia.Controls.Primitives.Popup>("PluginListsPopup")!.Child!;
        List<string?> Shown() => [.. lists.Visible<TextBlock>().Select(text => text.Text)];
        Button Link(string content) => lists.Visible<Button>().Single(button => button.Content as string == content);

        // The list of Meerkat is read by everybody, so nothing about an account stands in its row.
        Assert.DoesNotContain("Choose account", lists.Visible<Button>().Select(button => button.Content as string));

        // There is one field until the address answered as one does that wants a sign-in.
        Headless.Click(window, window.FindControl<Button>("StartAddPluginList")!);
        Headless.Settle(window);
        var field = Assert.Single(lists.Visible<TextBox>());
        field.Text = "https://git.acme.example/api/v4/projects/7/repository/files/PluginList.xml/raw?ref=main";
        Headless.Settle(window);

        Picture(window, "lists-sign-in");
        Assert.Contains(
            "No plugin list at this address · the server answered 404 Not Found. If the list needs a sign-in, choose an account with an access token for git.acme.example.",
            Shown());

        // No token is typed for the list: the field offers the accounts, and what adds one on the spot.
        var account = window.FindControl<AccountInput>("NewPluginListAccount")!;
        Assert.True(account.IsEffectivelyVisible);
        Assert.False(window.FindControl<Button>("AddPluginList")!.IsEffectivelyEnabled);
        Headless.Click(window, account.Visible<Button>().Single(button => button.Name == "NewAccountButton"));
        Headless.Settle(window);
        var boxes = account.Visible<TextBox>().ToList();
        Assert.Equal(2, boxes.Count);
        Assert.Equal('●', boxes[1].PasswordChar);
        boxes[0].Text = "GitLab Acme";
        boxes[1].Text = "glpat-of-the-team";
        Headless.Click(window, account.Visible<Button>().Single(button => button.Content as string == "Add and use"));
        Headless.Settle(window);

        Assert.Equal("GitLab Acme", Assert.Single(accounts.All()).Name);
        Assert.Contains("· 2 plugins", Shown());
        Headless.Click(window, window.FindControl<Button>("AddPluginList")!);
        Headless.Settle(window);

        Picture(window, "lists-signed-in");
        var texts = Shown();
        Assert.Contains("signs in", texts);
        Assert.DoesNotContain("glpat-of-the-team", texts);
        Assert.Empty(lists.Visible<TextBox>());
        Assert.True(registry.Lists[1].HasToken);

        // The account is changed where the list stands, and let go of there.
        Headless.Click(window, Link("Change account"));
        Headless.Settle(window);
        Picture(window, "lists-account");
        Assert.Empty(lists.Visible<TextBox>());
        Assert.Contains("The token of this account is sent to git.acme.example only. It is renewed on the page Accounts.", Shown());

        Headless.Click(window, Link("No account"));
        Headless.Settle(window);

        Assert.False(registry.Lists[1].HasToken);
        Assert.DoesNotContain("signs in", Shown());
        Assert.Single(accounts.All());
        _ = Link("Choose account");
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
        Assert.False(window.FindControl<Button>("OpenPluginsFolder")!.IsEffectivelyVisible);

        viewModel.SelectPlugins();
        Headless.Settle(window);

        // Nobody is asked for the list by opening the page.
        Assert.Equal(0, source.Asked);
        var texts = Texts(window);
        // What matters most about plugins stands below the title of their page.
        Assert.Contains("Choose what Meerkat watches, or add more. Plugins run with your permissions.", texts);
        Assert.Contains("INSTALLED", texts);
        Assert.Contains("No plugin is installed.", texts);
        Assert.Contains("AVAILABLE", texts);
        Assert.Contains("from Meerkat plugin list", texts);
        Assert.Contains("· not read yet", texts);
        Assert.DoesNotContain("Deploys", texts);
        Assert.DoesNotContain("Monitor", texts);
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
        Assert.Contains("Installed", texts);
        Assert.Contains("Printer", texts);
        Assert.Contains("Runs on Linux only.", texts);

        // A row each, one below the other.
        var repositories = window.Visible<Button>().Where(button => button.Content as string == "Repository").ToList();
        Assert.Equal(2, repositories.Count);
        Assert.True(Top(repositories[0], window) < Top(repositories[1], window));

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

    // The row of an installed plugin says what Meerkat found in its code: a word each, spelled out by "Details".
    [Fact]
    public Task TheRowOfAPlugin_SaysWhatItCanDo_AndSpellsItOutOnRequest() => Headless.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("meerkat-settings-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "Acme.Deploys"));

        // The code of Meerkat itself stands in for that of a plugin: it does nearly all there is.
        var code = Meerkat.Platform.Plugins.AssemblyInspection.Read(File.ReadAllBytes(typeof(PluginViewModel).Assembly.Location))!;
        var found = Meerkat.Platform.Plugins.PluginFindings.Of("Acme.Deploys", new Dictionary<string, Meerkat.Platform.Plugins.AssemblyFacts> { ["Acme.Deploys.dll"] = code });
        var plugin = new PluginViewModel(Assert.Single(new Meerkat.App.Plugins.PluginCatalog([root]).Plugins), found: found);
        var (window, viewModel) = Show(plugins: [plugin]);

        viewModel.SelectPlugins();
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("Starts programs", texts);
        Assert.Contains("Reads notes", texts);
        Assert.DoesNotContain("Uses files", texts);
        Assert.Contains($"+ {plugin.QuietAbilities.Count} more · What Meerkat found", texts);
        Assert.DoesNotContain("NEEDS YOUR TRUST", texts);
        Picture(window, "plugin-abilities");

        plugin.ToggleAbilitiesCommand.Execute(null);
        Headless.Settle(window);

        texts = Texts(window);
        Assert.Contains("NEEDS YOUR TRUST", texts);
        Assert.Contains("COMMON", texts);
        Assert.Contains("Uses files", texts);
        Assert.Contains("Hide", texts);
        Assert.Contains(plugin.AbilitiesNote, texts);

        // The plugin declares nothing, and nothing is said about that.
        Assert.DoesNotContain("not declared by the author", texts);
        Assert.DoesNotContain("Author", texts);
        Picture(window, "plugin-abilities-details");
        window.Close();
    });

    // What the author declared stands beside what Meerkat found, and where the two differ the line says so.
    [Fact]
    public Task WhatMeerkatFound_ShowsWhatTheAuthorSays_AndMarksWhatDiffers() => Headless.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("meerkat-settings-").FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "Acme.Deploys")).FullName;
        File.WriteAllText(
            Path.Combine(folder, "Acme.Deploys.xml"),
            "<Plugin xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\"><Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author>" +
            "<Description>Says which version runs where.</Description><Capabilities>" +
            "<Capability Id=\"programs\">Runs kubectl to list the pods.</Capability><Capability Id=\"ssh\">Asks your servers which version runs.</Capability>" +
            "</Capabilities></Plugin>");
        var found = Meerkat.Platform.Plugins.PluginFindings.Of("Acme.Deploys", new Dictionary<string, Meerkat.Platform.Plugins.AssemblyFacts>
        {
            ["Acme.Deploys.dll"] = new("Acme.Deploys", new Version(1, 0), new Dictionary<string, Version>(), new HashSet<string> { "System.Diagnostics.Process", "System.Diagnostics.Process.Start", "System.Net.Http.HttpClient" }, new HashSet<string>()),
        });
        var plugin = new PluginViewModel(Assert.Single(new Meerkat.App.Plugins.PluginCatalog([root]).Plugins), found: found);
        var (window, viewModel) = Show(plugins: [plugin]);
        viewModel.SelectPlugins();
        Headless.Settle(window);

        // The row names what was found, as for a plugin that declares nothing.
        var texts = Texts(window);
        Assert.Contains("Starts programs", texts);
        Assert.DoesNotContain("Uses SSH", texts);
        Assert.DoesNotContain("Runs kubectl to list the pods.", texts);
        Assert.Contains("+ 1 more · What Meerkat found", texts);

        plugin.ToggleAbilitiesCommand.Execute(null);
        Headless.Settle(window);

        texts = Texts(window);
        Assert.Contains("Runs kubectl to list the pods.", texts);
        Assert.Contains("Uses SSH", texts);
        Assert.Contains("Asks your servers which version runs.", texts);
        Assert.Single(texts, text => text == "declared, not seen in the code");
        Assert.Single(texts, text => text == "not declared by the author");
        Picture(window, "plugin-abilities-declared");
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
    public Task Navigation_SetsTheWidgetsOfMeerkatApartFromThoseOfPlugins() => Headless.Run(() =>
    {
        var (window, viewModel) = Show(fromPlugin: true);

        // What Meerkat brings comes first, whatever the order they were handed over in.
        Assert.Equal(["General", "Machines", "Shortcuts", "Plugins", "About", "Notes", "Deploys"], viewModel.NavigationItems.Select(item => item.Title));
        Assert.Equal([null, null, null, null, null, "WIDGETS", "PLUGINS"], viewModel.NavigationItems.Select(item => item.Group));
        var texts = Texts(window);
        Assert.Contains("WIDGETS", texts);
        Assert.Contains("PLUGINS", texts);
        Picture(window, "navigation-plugins");

        // Their shortcuts are told apart the same way.
        viewModel.SelectShortcuts();
        Headless.Settle(window);

        texts = Texts(window);
        Assert.True(texts.IndexOf("FROM WIDGETS") < texts.IndexOf("Quick note"));
        Assert.True(texts.IndexOf("Quick note") < texts.IndexOf("FROM PLUGINS"));
        Assert.True(texts.IndexOf("FROM PLUGINS") < texts.IndexOf("Deploy"));
        Picture(window, "shortcuts-plugins");

        // A heading with nothing below it says nothing: it goes with the last widget that is switched off.
        viewModel.NavigationItems.Single(item => item.Title == "Deploys").Widget!.IsEnabled = false;
        Headless.Settle(window);

        texts = Texts(window);
        Assert.Contains("FROM WIDGETS", texts);
        Assert.DoesNotContain("FROM PLUGINS", texts);
        Assert.DoesNotContain("Deploy", texts);
        window.Close();
    });

    [Fact]
    public Task Navigation_HasNoHeadingForPlugins_WhenNoPluginAddedAWidget() => Headless.Run(() =>
    {
        var (window, viewModel) = Show();

        Assert.Contains("WIDGETS", Texts(window));
        Assert.DoesNotContain("PLUGINS", Texts(window));

        viewModel.SelectShortcuts();
        Headless.Settle(window);

        Assert.Contains("FROM WIDGETS", Texts(window));
        Assert.DoesNotContain("FROM PLUGINS", Texts(window));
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
        Assert.Contains("Your version, updates and where to get help.", texts);
        Assert.Contains("UPDATES", texts);
        Assert.Contains("Channel", texts);
        Assert.DoesNotContain("Monitor", texts);
        // Without a newer version the card says what the one that runs brought, from the changelog it was built with.
        Assert.True(window.FindControl<StackPanel>("ReleaseNotes")!.IsEffectivelyVisible);
        Assert.Contains("What's new in 1.0.0", texts);
        Assert.NotNull(window.ButtonWith("Check now"));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string is "Download" or "Restart and install");
        Assert.StartsWith("1.0.0 · ", window.FindControl<TextBlock>("VersionLine")!.Text, StringComparison.Ordinal);
        Assert.NotNull(window.ButtonWith("Copy"));
        Picture(window, "about");

        // The channel is one of two choices, side by side.
        Assert.True(window.FindControl<RadioButton>("StableChannel")!.IsChecked);
        window.Click(window.FindControl<RadioButton>("PrereleaseChannel")!);
        Assert.Equal(UpdateChannel.Prerelease, _updates.Settings.Current.Updates.Channel);
        Assert.False(window.FindControl<RadioButton>("StableChannel")!.IsChecked);

        // What few change is folded away, and stored like everything else.
        Assert.False(IsShown(window, "DownloadUpdatesInBackground"));
        window.Click(window.FindControl<ToggleButton>("UpdateAdvanced")!);
        Assert.True(_updates.Settings.Current.Updates.DownloadInBackground);
        // With the notes of the version above it the page is longer than the window; what is clicked has to be in view.
        var background = window.FindControl<ToggleButton>("DownloadUpdatesInBackground")!;
        background.BringIntoView();
        Headless.Settle(window);
        window.Click(background);
        Assert.False(_updates.Settings.Current.Updates.DownloadInBackground);
        Assert.Contains("1 changed", Texts(window));
        Picture(window, "about-advanced");

        ClickInView(window, window.FindControl<Button>("ResetUpdates")!);
        Assert.True(_updates.Settings.Current.Updates.DownloadInBackground);

        ClickInView(window, window.ButtonWith("Repository on GitHub"));
        ClickInView(window, window.ButtonWith("Changelog"));
        ClickInView(window, window.ButtonWith("Report a problem"));
        Assert.Equal(
            [
                new Uri("https://github.com/dominique-boerner/meerkat"),
                new Uri("https://github.com/dominique-boerner/meerkat/blob/main/CHANGELOG.md"),
                new Uri("https://github.com/dominique-boerner/meerkat/issues/new/choose"),
            ],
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
    public Task PageOfAPluginsWidget_SaysWhichPluginItIsFrom_AndIsWhereThePluginIsRemoved() => Headless.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("meerkat-settings-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "Acme.Deploys"));
        var noted = new List<string>();
        var plugin = new PluginViewModel(Assert.Single(new Meerkat.App.Plugins.PluginCatalog([root]).Plugins))
        {
            OpenFolder = _ => { },
            SetRemoval = pending => noted.Add(pending ? "remove" : "keep"),
        };
        var (window, viewModel) = Show(fromPlugin: true, widgetPlugin: plugin);
        Assert.False(IsShown(window, "PluginFoot"));

        viewModel.SelectWidget("deploys");
        Headless.Settle(window);

        // Below the title what the page is for, and at its foot the plugin and what can be done with it.
        var texts = Texts(window);
        Assert.Contains("Says which version runs where.", texts);
        Assert.True(IsShown(window, "PluginFoot"));
        Assert.Contains("Acme.Deploys", texts);
        Assert.NotNull(window.ButtonWith("Open folder"));
        Picture(window, "plugin-foot");

        // Removing asks first, as it does on the page of the plugins.
        window.Click(window.ButtonWith("Remove plugin …"));
        Assert.Contains(plugin.RemovalQuestion, Texts(window));
        Assert.Empty(noted);
        window.Click(window.ButtonWith("Remove"));

        Assert.Equal(["remove"], noted);
        Assert.Contains("Is removed when Meerkat restarts.", Texts(window));
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == "Remove plugin …");

        // A widget of Meerkat is of no plugin.
        viewModel.SelectWidget("notes");
        Headless.Settle(window);
        Assert.False(IsShown(window, "PluginFoot"));
        window.Close();
    });

    // The foot of the page says what the plugin can do in the words of its row, and spells it out only on request.
    [Fact]
    public Task PageOfAPluginsWidget_NamesWhatThePluginCanDo_AsItsRowDoes() => Headless.Run(() =>
    {
        // The code of Meerkat itself stands in for that of a plugin: it does nearly all there is.
        var code = Meerkat.Platform.Plugins.AssemblyInspection.Read(File.ReadAllBytes(typeof(PluginViewModel).Assembly.Location))!;
        var plugin = PluginThatWasRead(Found(code));
        var (window, viewModel) = Show(fromPlugin: true, widgetPlugin: plugin);

        viewModel.SelectWidget("deploys");
        Headless.Settle(window);

        var more = $"+ {plugin.QuietAbilities.Count} more · What Meerkat found";
        var texts = Texts(window);
        Assert.True(IsShown(window, "PluginFound"));
        Assert.Contains("What this plugin can do", texts);
        Assert.Contains("Starts programs", texts);
        Assert.Contains("Reads notes", texts);
        Assert.DoesNotContain("Uses files", texts);
        Assert.DoesNotContain("NEEDS YOUR TRUST", texts);
        Assert.DoesNotContain("COMMON", texts);
        Picture(window, "plugin-foot-abilities");

        window.Click(window.ButtonWith(more));

        texts = Texts(window);
        Assert.Contains("NEEDS YOUR TRUST", texts);
        Assert.Contains("COMMON", texts);
        Assert.Contains("Uses files", texts);
        Assert.Contains(plugin.AbilitiesNote, texts);
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content as string == more);
        Picture(window, "plugin-foot-abilities-details");

        window.Click(window.ButtonWith("Hide"));

        texts = Texts(window);
        Assert.Contains("Starts programs", texts);
        Assert.DoesNotContain("NEEDS YOUR TRUST", texts);
        Assert.DoesNotContain("Uses files", texts);
        Assert.NotNull(window.ButtonWith(more));
        window.Close();
    });

    [Fact]
    public Task PageOfAPluginsWidget_SaysThatTheCodeCouldNotBeRead_InPlaceOfTheWords() => Headless.Run(() =>
    {
        var (window, viewModel) = Show(fromPlugin: true, widgetPlugin: PluginThatWasRead(Meerkat.Platform.Plugins.PluginFindings.Unread));

        viewModel.SelectWidget("deploys");
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("What this plugin can do", texts);
        Assert.Contains("Meerkat could not check the code of this plugin.", texts);
        Assert.DoesNotContain("NEEDS YOUR TRUST", texts);
        Assert.DoesNotContain(window.Visible<Button>(), button => button.Content is string text && (text.EndsWith("What Meerkat found", StringComparison.Ordinal) || text == "Hide"));
        Picture(window, "plugin-foot-abilities-unread");
        window.Close();
    });

    // In the row such a plugin has no line at all, so the page is the only place to look at what is common.
    [Fact]
    public Task PageOfAPluginsWidget_OffersWhatMeerkatFoundAlone_WhereNothingNeedsTrust() => Headless.Run(() =>
    {
        var code = new Meerkat.Platform.Plugins.AssemblyFacts(
            "Acme.Deploys",
            new Version(1, 0),
            new Dictionary<string, Version>(),
            new HashSet<string>(["System.Net.Http.HttpClient"], StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal));
        var plugin = PluginThatWasRead(Found(code));
        Assert.False(plugin.ShowsAbilities);
        var (window, viewModel) = Show(fromPlugin: true, widgetPlugin: plugin);

        viewModel.SelectWidget("deploys");
        Headless.Settle(window);

        var texts = Texts(window);
        Assert.Contains("What this plugin can do", texts);
        Assert.DoesNotContain("COMMON", texts);
        Assert.DoesNotContain(window.Visible<Border>(), border => border.Classes.Contains("ability"));
        Picture(window, "plugin-foot-abilities-common");

        window.Click(window.ButtonWith("What Meerkat found"));

        texts = Texts(window);
        Assert.Contains("COMMON", texts);
        Assert.DoesNotContain("NEEDS YOUR TRUST", texts);
        Assert.Single(window.Visible<Button>(), button => button.Content as string == "Hide");

        window.Click(window.ButtonWith("Hide"));

        Assert.DoesNotContain("COMMON", Texts(window));
        Assert.NotNull(window.ButtonWith("What Meerkat found"));
        window.Close();
    });

    private static Meerkat.Platform.Plugins.PluginFindings Found(Meerkat.Platform.Plugins.AssemblyFacts code) =>
        Meerkat.Platform.Plugins.PluginFindings.Of("Acme.Deploys", new Dictionary<string, Meerkat.Platform.Plugins.AssemblyFacts> { ["Acme.Deploys.dll"] = code });

    private static PluginViewModel PluginThatWasRead(Meerkat.Platform.Plugins.PluginFindings found)
    {
        var root = Directory.CreateTempSubdirectory("meerkat-settings-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "Acme.Deploys"));
        return new PluginViewModel(Assert.Single(new Meerkat.App.Plugins.PluginCatalog([root]).Plugins), found: found);
    }

    [Fact]
    public Task PageOfAWidget_DrawsAnActionAsAButtonWithWhatItCameTo_AndALinkThatOpensAPage() => Headless.Run(() =>
    {
        var opened = new List<Uri>();
        var answer = new TaskCompletionSource<WidgetActionResult>();
        var options = new WidgetOptionsViewModel(
            new Pressable
            {
                Options =
                [
                    new WidgetActionOption
                    {
                        Title = "Connection",
                        Hint = "Signs in with the chosen account and reads one repository.",
                        Label = "Test connection",
                        Run = _ => answer.Task,
                    },
                    new WidgetActionOption
                    {
                        Title = "Token",
                        Hint = "Needs the scope repo.",
                        Label = "Create a token on github.com",
                        Url = new Uri("https://github.com/settings/tokens/new?scopes=repo"),
                    },
                ],
            },
            openUrl: opened.Add);
        var (window, viewModel) = Show(notesPage: new WidgetOptionsView { DataContext = options });
        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // Title and hint at the left, the button at the right, as every other row; nothing is said before it ran.
        var button = window.Visible<Button>().Single(candidate => candidate.Name == "ActionButton");
        Assert.Contains("Test connection", Texts(window));
        Assert.DoesNotContain(window.Visible<StackPanel>(), panel => panel.Name == "ActionResult");
        Assert.Empty(window.Visible<Avalonia.Controls.Shapes.Arc>());
        Picture(window, "action");

        // While it runs, the button turns and is off.
        window.Click(button);
        Headless.Settle(window);
        Assert.False(button.IsEnabled);
        Assert.Single(window.Visible<Avalonia.Controls.Shapes.Arc>());
        Picture(window, "action-running");

        answer.SetResult(WidgetActionResult.Success("Connected as dominique-boerner"));
        Headless.Settle(window);
        Assert.True(button.IsEnabled);
        Assert.Empty(window.Visible<Avalonia.Controls.Shapes.Arc>());
        Assert.Contains("Connected as dominique-boerner", Texts(window));
        Picture(window, "action-good");

        // A link says that it leaves Meerkat, and opens the address.
        var link = window.Visible<Button>().Single(candidate => candidate.Name == "ActionLinkButton");
        Assert.Equal("Create a token on github.com ↗", link.Content);
        window.Click(link);
        Assert.Equal([new Uri("https://github.com/settings/tokens/new?scopes=repo")], opened);

        answer = new TaskCompletionSource<WidgetActionResult>();
        window.Click(button);
        answer.SetResult(WidgetActionResult.Failure("401 · The token was rejected."));
        Headless.Settle(window);
        Assert.Contains("401 · The token was rejected.", Texts(window));
        Picture(window, "action-bad");
        window.Close();
    });

    [Fact]
    public Task PageOfAWidget_DrawsAListAsRows_WithARowThatAddsAnEntry() => Headless.Run(() =>
    {
        var entries = new List<(string Port, string Name)>();
        var options = new WidgetOptionsViewModel(new Pressable
        {
            Options =
            [
                new WidgetToggleOption { Title = "Show in the bar", Hint = "Only when a port stops answering.", Get = () => true, Set = _ => { } },
                new WidgetListOption
                {
                    Title = "Ports to watch",
                    Hint = "A dot turns red when nothing answers on the port.",
                    Columns = [new WidgetListColumn("Port") { IsCode = true, IsShort = true }, new WidgetListColumn("Name")],
                    Get = () => [.. entries.Select(entry => (IReadOnlyList<string>)[entry.Port, entry.Name])],
                    Add = texts =>
                    {
                        if (!int.TryParse(texts[0], out var port) || port is < 1 or > 65535)
                        {
                            return "Port must be a number between 1 and 65535.";
                        }

                        entries.Add((texts[0], texts[1]));
                        return null;
                    },
                    Remove = entries.RemoveAt,
                },
            ],
        });
        var (window, viewModel) = Show(notesPage: new WidgetOptionsView { DataContext = options });
        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // Empty, it is only the row an entry is typed into, which says in its fields what goes where.
        var lead = window.Visible<TextBox>().Single(box => box.Name == "ListLead");
        var main = window.Visible<TextBox>().Single(box => box.Name == "ListMain");
        Assert.Equal(("Port", "Name"), (lead.PlaceholderText, main.PlaceholderText));
        Assert.True(lead.Bounds.Width < main.Bounds.Width);
        Assert.DoesNotContain("Remove", window.Visible<Button>().Select(button => button.Content));
        Picture(window, "list-empty");

        foreach (var (port, name) in new[] { ("5432", "postgres"), ("8080", "orders-api"), ("6379", "redis") })
        {
            lead.Text = port;
            main.Text = name;
            window.Click(window.Visible<Button>().Single(button => button.Name == "ListAdd"));
            Headless.Settle(window);
        }

        Assert.Equal([("5432", "postgres"), ("8080", "orders-api"), ("6379", "redis")], entries);
        Assert.Equal(3, window.Visible<Button>().Count(button => Equals(button.Content, "Remove")));
        Assert.Equal((string.Empty, string.Empty), (lead.Text ?? string.Empty, main.Text ?? string.Empty));
        Picture(window, "list");

        // Enter adds as well; what is refused stays in the fields with what is wrong below the list.
        lead.Text = "80800";
        main.Text = "orders-api";
        main.Focus();
        window.Press(Key.Enter);
        Headless.Settle(window);
        Assert.Equal("Port must be a number between 1 and 65535.", window.Visible<TextBlock>().Single(text => text.Name == "ListError").Text);
        Assert.Equal("80800", lead.Text);
        Assert.Equal(3, entries.Count);
        Picture(window, "list-refused");

        // An entry goes without a question, and can be put back for as long as the page is open.
        lead.Text = string.Empty;
        main.Text = string.Empty;
        window.Click(window.Visible<Button>().Where(button => Equals(button.Content, "Remove")).ElementAt(1));
        Headless.Settle(window);
        Assert.Equal([("5432", "postgres"), ("6379", "redis")], entries);
        Assert.Contains("Removed 8080 orders-api", Texts(window));
        Picture(window, "list-removed");

        window.Click(window.ButtonWith("Undo"));
        Headless.Settle(window);
        Assert.Equal([("5432", "postgres"), ("6379", "redis"), ("8080", "orders-api")], entries);
        Assert.DoesNotContain(window.Visible<Border>(), border => border.Name == "ListRemoved");
        window.Close();
    });

    [Fact]
    public Task PageOfAWidget_IsDrawnFromTheOptionsTheWidgetDescribes() => Headless.Run(() =>
    {
        var widget = new DescribedWidget();
        var (page, description) = WidgetSettingsPages.Create(widget);
        var (window, viewModel) = Show(notesPage: page, notesSubtitle: description);

        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // What most set is in view, with what the widget draws by itself below, and the rest is folded away.
        var texts = Texts(window);
        Assert.Contains("Which images are scanned.", texts);
        Assert.Contains("Scan images", texts);
        Assert.Contains("Looks for known vulnerabilities.", texts);
        Assert.Contains("Refresh", texts);
        Assert.Contains("the machines of the widget", texts);

        // What the widget draws comes first, and the options have the heading the widget gave them.
        Assert.Contains("SCAN", texts);
        var options = window.Visible<Border>().Single(border => border.Name == "Options" && border.DataContext is WidgetOptionsViewModel);
        var section = window.Visible<TextBlock>().Single(text => text.Text == "the machines of the widget");
        Assert.True(window.Middle(section).Y < window.Middle(options).Y);
        Assert.Contains("Advanced settings", texts);
        Assert.Contains("(3)", texts);
        Assert.DoesNotContain("Scan at", texts);
        Assert.DoesNotContain("the page the widget drew before", texts);
        Assert.Equal(0, widget.PagesAsked);
        Picture(window, "options");

        // Few answers are buttons side by side, and a click stores at once.
        window.Click(window.Visible<RadioButton>().Single(choice => choice.Content as string == "Fast"));
        Assert.Equal("fast", widget.Refresh);

        ClickInView(window, window.Visible<ToggleButton>().Single(toggle => toggle.Name == "Advanced" && toggle.DataContext is WidgetOptionsViewModel));
        Headless.Settle(window);
        Assert.Contains("Scan at", Texts(window));
        Assert.Contains("Warn from", Texts(window));

        // What is typed is handed over with Enter; what the widget refuses stays, with the reason below.
        var time = window.Visible<TextBox>().Single(box => box.DataContext is TextRowViewModel);
        time.BringIntoView();
        Headless.Settle(window);
        time.Focus();
        time.SelectAll();
        window.Type("soon");
        window.Press(Key.Enter);
        Headless.Settle(window);
        Assert.Equal("03:00", widget.Time);
        Assert.Contains("Enter the time as hh:mm.", Texts(window));

        time.SelectAll();
        window.Type("04:30");
        window.Press(Key.Enter);
        Headless.Settle(window);
        Assert.Equal("04:30", widget.Time);
        Assert.DoesNotContain("Enter the time as hh:mm.", Texts(window));
        Assert.Contains("1 changed", Texts(window));
        Picture(window, "options-advanced");

        // Leaving the field hands over as well, as there is no button to save.
        time.SelectAll();
        window.Type("05:00");
        window.Visible<ComboBox>().Single(box => box.DataContext is ChoiceRowViewModel).Focus();
        Headless.Settle(window);
        Assert.Equal("05:00", widget.Time);

        var reset = window.Visible<Button>().Single(button => button.Name == "Reset" && button.DataContext is WidgetOptionsViewModel);
        ClickInView(window, reset);
        Headless.Settle(window);
        Assert.Equal("03:00", widget.Time);
        Assert.Equal("03:00", time.Text);
        Assert.DoesNotContain("1 changed", Texts(window));

        // Switching the scan off takes its details away, and with them the fold.
        var scan = window.Visible<ToggleButton>().Single(toggle => toggle.DataContext is ToggleRowViewModel { Title: "Scan images" });
        ClickInView(window, scan);
        Headless.Settle(window);
        Assert.False(widget.Scan);
        Assert.DoesNotContain("Advanced settings", Texts(window));
        Assert.DoesNotContain("Scan at", Texts(window));
        window.Close();
    });

    [Fact]
    public void AWidgetThatDescribesNoOptions_KeepsThePageItDraws()
    {
        var widget = new DescribedWidget { Describes = false };

        var (page, description) = WidgetSettingsPages.Create(widget);

        Assert.Equal("the page the widget drew before", Assert.IsType<TextBlock>(page).Text);
        Assert.Null(description);
        Assert.Equal(1, widget.PagesAsked);
    }

    [Fact]
    public Task ThePageOfGit_IsTheSignInAndTheProjects_ThenWhatIsShown() => Headless.Run(() =>
    {
        var store = new Git.GitSettingsStore();
        var secrets = new Meerkat.Tests.Git.InMemorySecretStore();
        var factory = new Meerkat.Tests.Git.FakeGitProviderFactory();
        var core = new GitProviders.GitProject("1", "acme/core");
        factory.Providers[GitProviders.GitProviderKind.GitLab].Projects.AddRange([core, new GitProviders.GitProject("2", "acme/web")]);
        store.Git.Projects = [core];
        secrets.Write(store.Git.SecretKey, "token");
        var source = new GitSettings.GitSettingsSource(store, secrets);
        var git = new GitSettings.GitSettingsPage(source, factory);

        var (window, viewModel) = Show(
            notesPage: new WidgetOptionsView { DataContext = new WidgetOptionsViewModel(git) },
            notesSubtitle: git.Description);
        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // Signed in, the row says how; the projects the widget shows are rows, and the rest is one click away.
        var texts = Texts(window);
        Assert.Contains("Which repositories show their runs, pull requests and reviews.", texts);
        Assert.Contains("SIGN-IN", texts);
        Assert.Contains("GitLab", texts);
        Assert.Contains("Connected as dev", texts);
        Assert.Contains("Change", texts);
        Assert.Contains("PROJECTS", texts);
        Assert.Contains("1 of 2", texts);
        Assert.Contains("acme/core", texts);
        Assert.DoesNotContain("acme/web", texts);
        Assert.Contains("+ Add a project …", texts);
        Assert.Contains("SHOW", texts);
        Assert.Contains("Only runs I triggered", texts);
        Assert.Contains("(2)", texts);
        Assert.DoesNotContain("Server URL", texts);
        Assert.DoesNotContain("Test connection", texts);
        var project = window.Visible<TextBlock>().Single(text => text.Text == "acme/core");
        var show = window.Visible<TextBlock>().Single(text => text.Text == "Only runs I triggered");
        Assert.True(window.Middle(project).Y < window.Middle(show).Y);
        Picture(window, "git");

        ClickInView(window, window.Visible<ToggleButton>().Single(toggle => toggle.DataContext is ToggleRowViewModel { Title: "Only runs I triggered" }));
        Headless.Settle(window);
        Assert.False(store.Git.OnlyMyBranches);

        ClickInView(window, window.Visible<ToggleButton>().Single(toggle => toggle.Name == "Advanced" && toggle.DataContext is WidgetOptionsViewModel));
        Headless.Settle(window);
        texts = Texts(window);
        Assert.Contains("Interval", texts);
        Assert.Contains("Server URL", texts);
        Picture(window, "git-advanced");
        window.Close();
    });

    [Fact]
    public Task ThePageOfServices_IsTheListOfWhatIsWatched_AndNothingElse() => Headless.Run(() =>
    {
        var store = new FakeStore();
        store.Save(Meerkat.Widgets.Services.ServicesWidget.WidgetId, new ServicesSettings.ServicesWidgetSettings
        {
            Endpoints = [new() { Name = "Wiki", Url = "https://wiki.example.com" }],
        });
        var source = new ServicesSettings.ServicesSettingsSource(store);
        var services = new ServicesSettings.ServicesSettingsPage(source, new Services.FakeChecker());

        var (window, viewModel) = Show(
            notesPage: new WidgetOptionsView { DataContext = new WidgetOptionsViewModel(services) },
            notesSubtitle: services.Description);
        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // The services are rows of a card; with nothing to set for all of them there is no fold.
        var texts = Texts(window);
        Assert.Contains("Services you depend on, like GitHub or npm. A card appears when one is down.", texts);
        Assert.Contains("WATCHED", texts);
        Assert.Contains("Wiki", texts);
        Assert.Contains("https://wiki.example.com", texts);
        Assert.Contains("+ Add a service …", texts);
        Assert.DoesNotContain("Advanced settings", texts);
        Assert.DoesNotContain("Popular:", texts);
        Picture(window, "services");

        // Adding opens the form in the last row, with the well-known services one click away.
        ClickInView(window, window.Visible<Button>().Single(button => button.Content as string == "+ Add a service …"));
        Headless.Settle(window);
        texts = Texts(window);
        Assert.Contains("Add a service", texts);
        Assert.Contains("Popular:", texts);
        Assert.Contains("Template", texts);
        ClickInView(window, window.Visible<Button>().Single(button => button.Content as string == "npm"));
        Headless.Settle(window);
        Assert.Equal(["Wiki", "npm"], source.Current.Endpoints.Select(endpoint => endpoint.Name));
        Picture(window, "services-add");
        window.Close();
    });

    [Fact]
    public Task ThePageOfNotes_IsTheFolder_ThenWhatHappensToTheTasks() => Headless.Run(() =>
    {
        var store = new Notes.NotesSettingsStore();
        var notes = new NotesSettings.NotesSettingsPage(new NotesSettings.NotesSettingsSource(store));

        var (window, viewModel) = Show(
            notesPage: new WidgetOptionsView { DataContext = new WidgetOptionsViewModel(notes) },
            notesSubtitle: notes.Description);
        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // The folder first, then the tasks under their heading; nothing here is for few only, so there is no fold.
        var texts = Texts(window);
        Assert.Contains("Where your notes are stored and what happens to finished tasks.", texts);
        Assert.Contains("STORAGE", texts);
        Assert.Contains("Notes folder", texts);
        Assert.Contains("TASKS", texts);
        Assert.Contains("Completed tasks", texts);
        Assert.Contains("Tasks below the status bar", texts);
        Assert.DoesNotContain("Advanced settings", texts);
        var folder = window.Visible<TextBlock>().Single(text => text.Text == "Notes folder");
        var tasks = window.Visible<TextBlock>().Single(text => text.Text == "Completed tasks");
        Assert.True(window.Middle(folder).Y < window.Middle(tasks).Y);
        Assert.True(window.Visible<RadioButton>().Single(choice => choice.Content as string == "Archive").IsChecked);
        Picture(window, "notes");

        ClickInView(window, window.Visible<RadioButton>().Single(choice => choice.Content as string == "Delete"));
        ClickInView(window, window.Visible<ToggleButton>().Single(toggle => toggle.DataContext is ToggleRowViewModel { Title: "Tasks below the status bar" }));
        Headless.Settle(window);
        Assert.Equal((NotesSettings.CompletedTaskHandling.Delete, true), (store.Notes.CompletedTasks, store.Notes.PinTasks));
        window.Close();
    });

    [Fact]
    public Task ThePageOfServer_IsItsMachines_WithTheRefreshRateAmongWhatFewChange() => Headless.Run(() =>
    {
        var store = new FakeStore();
        var registry = new MachineRegistry(store, store);
        registry.Save(new SshMachine { Name = "build", Address = "build.example.org" });
        var source = new ServerSettings.ServerSettingsSource(store, registry);
        var changes = 0;
        source.Changed += (_, _) => changes++;
        var server = new ServerSettings.ServerSettingsPage(source, new Server.FakeProbe(), registry);

        var (window, viewModel) = Show(
            notesPage: new WidgetOptionsView { DataContext = new WidgetOptionsViewModel(server) },
            notesSubtitle: server.Description);
        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // The machines, and below them only what few change: there is nothing else to set for all machines at once.
        var texts = Texts(window);
        Assert.Contains("When Meerkat warns you about full disks and failed services.", texts);
        Assert.Contains("MACHINES", texts);
        Assert.Contains("+ Add a machine …", texts);
        Assert.Contains("Advanced settings", texts);
        Assert.Contains("(1)", texts);
        Assert.DoesNotContain("Refresh", texts);
        Assert.Equal(0, changes);
        Picture(window, "server");

        // A machine is added in the section; what is watched on it is said in its row and stored.
        var section = (ServerSettings.ServerSettingsPageViewModel)window.Visible<Meerkat.Widgets.Server.Views.ServerSettingsView>().Single().DataContext!;
        section.AddMachineCommand.Execute(section.AvailableMachines.Single());
        section.Machines.Single().ServicesText = "docker";
        Headless.Settle(window);
        Assert.Equal(["docker"], source.Current.Machines.Single().Services);
        texts = Texts(window);
        Assert.Contains("build.example.org", texts);
        Assert.Contains("WARN ME", texts);
        Assert.Contains("Disk yellow %", texts);
        var machine = window.Visible<TextBlock>().Single(text => text.Text == "build.example.org");
        var advanced = window.Visible<ToggleButton>().Single(toggle => toggle.Name == "Advanced" && toggle.DataContext is WidgetOptionsViewModel);
        Assert.True(window.Middle(machine).Y < window.Middle(advanced).Y);

        ClickInView(window, advanced);
        Headless.Settle(window);
        ClickInView(window, window.Visible<RadioButton>().Single(choice => choice.Content as string == "Fast"));
        Assert.Equal(ServerSettings.RefreshRate.Fast, source.Current.Refresh);
        Assert.Contains("1 changed", Texts(window));
        Picture(window, "server-advanced");
        window.Close();
    });

    [Fact]
    public Task ThePageOfDocker_IsItsOptions_WithTheMachinesBelowThem() => Headless.Run(() =>
    {
        var store = new FakeStore();
        var registry = new MachineRegistry(store, store);
        registry.Save(new SshMachine { Name = "build", Address = "build.example.org" });
        var stored = new DockerWidgetSettings { Refresh = RefreshRate.Economical };
        stored.Security.ReportFrom = ReportThreshold.High;
        store.Save(DockerWidget.WidgetId, stored);
        var source = new DockerSettingsSource(store, registry);
        var changes = 0;
        source.Changed += (_, _) => changes++;
        var docker = new DockerSettingsPage(source, new NoDistributions(), registry, shells: null, new FakeSshClient());

        var (window, viewModel) = Show(
            notesPage: new WidgetOptionsView { DataContext = new WidgetOptionsViewModel(docker) },
            notesSubtitle: docker.Description);
        viewModel.SelectWidget("notes");
        Headless.Settle(window);

        // The machines first, this computer among them, then the scan under its heading, then what few change.
        var texts = Texts(window);
        Assert.Contains("Which containers Meerkat watches and when it warns you about images.", texts);
        Assert.Contains("MACHINES", texts);
        Assert.Contains("This computer", texts);
        Assert.Contains("+ Add a machine …", texts);
        Assert.Contains("IMAGE SCAN", texts);
        Assert.Contains("Scan images", texts);
        Assert.Contains("Report from", texts);
        Assert.Contains("Advanced settings", texts);
        Assert.Contains("(4)", texts);
        Assert.Contains("1 changed", texts);
        Assert.DoesNotContain("Refresh", texts);
        Assert.True(window.Visible<RadioButton>().Single(choice => choice.Content as string == "High and critical").IsChecked);
        var machines = window.Visible<TextBlock>().Single(text => text.Text == "This computer");
        var scan = window.Visible<TextBlock>().Single(text => text.Text == "Scan images");
        Assert.True(window.Middle(machines).Y < window.Middle(scan).Y);
        Assert.Equal(0, changes);
        Picture(window, "docker");

        ClickInView(window, window.Visible<ToggleButton>().Single(toggle => toggle.Name == "Advanced" && toggle.DataContext is WidgetOptionsViewModel));
        Headless.Settle(window);
        Assert.Contains("Scan daily at", Texts(window));
        Assert.DoesNotContain("WSL distribution", Texts(window));
        ClickInView(window, window.Visible<RadioButton>().Single(choice => choice.Content as string == "Fast"));
        Assert.Equal(RefreshRate.Fast, source.Current.Refresh);
        Assert.Equal(1, changes);

        // A machine is added in the section, and what is set there is stored as well.
        var section = (DockerSettingsPageViewModel)window.Visible<DockerSettingsView>().Single().DataContext!;
        section.AddMachineCommand.Execute(section.AvailableMachines.Single());
        section.Machines.Single().ScanImages = true;
        Headless.Settle(window);
        Assert.True(source.Current.Machines.Single().ScanImages);
        Assert.Contains("build.example.org", Texts(window));
        Picture(window, "docker-advanced");

        // Without the scan of this computer the details stay, for the machine, but for what is about this computer.
        ClickInView(window, window.Visible<ToggleButton>().Single(toggle => toggle.DataContext is ToggleRowViewModel { Title: "Scan images" }));
        Headless.Settle(window);
        Assert.False(source.Current.Security.ScanLocalImages);
        Assert.Contains("(3)", Texts(window));
        Assert.DoesNotContain("Do not scan this computer on battery power", Texts(window));

        // Choosing another page and coming back empties no choice.
        var stillStored = changes;
        viewModel.SelectMachines();
        Headless.Settle(window);
        viewModel.SelectWidget("notes");
        Headless.Settle(window);
        Assert.Equal(stillStored, changes);
        Assert.Equal((RefreshRate.Fast, ReportThreshold.High), (source.Current.Refresh, source.Current.Security.ReportFrom));
        window.Close();
    });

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
    public Task APlugin_IsInstalledFromTheList_OnceItsQuestionIsAnswered() => Headless.Run(() =>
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
        var source = new ListSource { Download = $"<Version>1.4.0</Version><Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>{hash}</Sha256></Download><Capabilities><Capability Id=\"network\">Asks your servers which version runs.</Capability></Capabilities>" };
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

        // It is fetched and looked into, and Meerkat asks before anything is put in place. This one is no
        // assembly, so Meerkat says that it could not look.
        window.Click(install);
        Headless.Settle(window);

        var question = window.FindControl<Border>("PluginQuestion")!;
        Assert.True(question.IsEffectivelyVisible);
        Assert.Contains("Install “Deploys”?", Texts(window));
        Assert.Contains("Meerkat could not check its code, so it cannot say what this plugin can do.", Texts(window));
        Assert.Contains("Plugins run with your rights. Install only plugins you trust.", Texts(window));

        // What the list says the author declares stands in the question, in the words of the author.
        Assert.Contains("Connect to the internet and your network", Texts(window));
        // Meerkat could not look, so it does not say that it saw nothing of it.
        Assert.Contains("Asks your servers which version runs.", Texts(window));
        Assert.DoesNotContain("declared, not seen in the code", Texts(window));
        Assert.Empty(installer.Staged());
        Picture(window, "question");

        window.Click(window.FindControl<Button>("QuestionCancel")!);
        Headless.Settle(window);

        Assert.False(question.IsEffectivelyVisible);
        Assert.Empty(installer.Staged());

        window.Click(window.ButtonWith("Install"));
        Headless.Settle(window);
        window.Click(window.FindControl<Button>("QuestionConfirm")!);
        Headless.Settle(window);

        Assert.False(question.IsEffectivelyVisible);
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

    [Fact]
    public Task ASwitch_SlidesToItsOtherEnd_AndJumpsWhereTheSystemAsksForNoMotion() => Headless.Run(() =>
    {
        var (window, _) = Show();
        var toggle = window.FindControl<ToggleButton>("HideFromScreenCapture")!;
        var knob = toggle.All<Border>().Single(border => border.Name == "Knob");
        var track = toggle.All<Border>().Single(border => border.Name == "Track");
        Assert.True(window.IsAnimated);
        Assert.Equal(3, knob.Margin.Left);

        // On its way the knob is between the ends, which is what makes the change visible.
        Assert.IsType<Avalonia.Animation.ThicknessTransition>(Assert.Single(knob.Transitions!));
        Assert.IsType<Avalonia.Animation.BrushTransition>(Assert.Single(track.Transitions!));
        toggle.IsChecked = true;
        Assert.InRange(knob.Margin.Left, 3, 18.9);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (knob.Margin.Left < 19 && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(20);
            Headless.Settle();
        }

        // At its end it keeps the same distance from the edge as at the start.
        Assert.Equal(19, knob.Margin.Left);
        Assert.Equal(track.Width - knob.Width - 3, knob.Margin.Left);

        // A window that opens shows what is on as on: nothing slides into place that did not change.
        var second = new SettingsWindow { DataContext = window.DataContext };
        second.Show();
        Headless.Settle(second);
        var opened = second.FindControl<ToggleButton>("HideFromScreenCapture")!.All<Border>().Single(border => border.Name == "Knob");
        Assert.Equal(19, opened.Margin.Left);
        second.Close();

        window.IsAnimated = false;
        Headless.Settle(window);
        toggle.IsChecked = false;
        Assert.Equal(3, knob.Margin.Left);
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
        bool canSwitchOffStatusBar = true,
        string? hotkeyWarning = null,
        Action? openSettingsFile = null,
        PluginViewModel? widgetPlugin = null,
        Control? notesPage = null,
        string? notesSubtitle = null,
        AccountRegistry? accounts = null)
    {
        updates ??= _updates;
        var store = new FakeStore();
        var machines = new MachinesPageViewModel(new MachineRegistry(store, store), new FakeSshClient(), ["build"]);
        var notes = new WidgetPageViewModel("notes", "Notes", isEnabled: true, notesPage ?? new TextBlock { Text = "page of the notes" }) { Subtitle = notesSubtitle };
        var quickNote = new WidgetHotkeyViewModel("notes/quick-note", "Quick note", "Notes", "Ctrl+Alt+N", "notes");

        // The widget of the plugin comes first, as the shell may hand them over in any order.
        var deploys = new WidgetPageViewModel("deploys", "Deploys", isEnabled: true, new TextBlock { Text = "page of the deploys" })
        {
            IsFromPlugin = true,
            Plugin = widgetPlugin,
            Subtitle = "Says which version runs where.",
        };
        var deploy = new WidgetHotkeyViewModel("deploys/deploy", "Deploy", "Deploys", "Ctrl+Alt+D", "deploys");
        var viewModel = new SettingsViewModel(
            updates.Settings,
            [new MonitorOption(null, "Primary monitor")],
            fromPlugin ? [deploys, notes] : [notes],
            updates.ViewModel,
            machines,
            fromPlugin ? [deploy, quickNote] : [quickNote],
            hotkeyWarning: hotkeyWarning,
            plugins: plugins,
            canHideFromScreenCapture: canHideFromScreenCapture,
            canSwitchOffStatusBar: canSwitchOffStatusBar,
            accounts: accounts is null ? null : new AccountsPageViewModel(accounts))
        {
            SuspendHotkeys = suspendHotkeys,
            OpenSettingsFile = openSettingsFile,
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

    // Set MEERKAT_PICTURES to a folder to see what the tests see, and MEERKAT_PICTURES_LOOK to Light to see it light.
    private static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES_LOOK") == "Light")
            {
                window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            }

            Headless.Settle(window);
            using var file = File.Create(Path.Combine(folder, $"settings-{name}-{Guid.NewGuid().ToString("N")[..6]}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    /// <summary>
    /// Whether the user sees the control of that name. A control in a row that is not shown was never
    /// put into the window, so asking the control itself whether it is visible would say yes.
    /// </summary>
    private static bool IsShown(Window window, string name) => window.Visible<Control>().Any(control => control.Name == name);

    /// <summary>Clicks a control of a page that may be longer than the window, where a click only reaches what is in view.</summary>
    private static void ClickInView(Window window, Control control)
    {
        control.BringIntoView();
        Headless.Settle(window);
        window.Click(control);
    }

    private static List<string?> Texts(Window window) => [.. window.Visible<TextBlock>().Select(text => text.Text)];

    // A combination as the keyboard of the computer the tests run on names it: a Mac has other names for its keys.
    private static string Shown(string stored) => ShortcutGesture.ToDisplayText(stored);

    private sealed class Resume(Action resume) : IDisposable
    {
        public void Dispose() => resume();
    }

    /// <summary>A computer whose WSL knows no distribution.</summary>
    private sealed class NoDistributions : Meerkat.Widgets.Docker.Containers.IWslDistributionCatalog
    {
        public Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
    }

    // The page a widget draws itself is obsolete; that Meerkat still shows it is what this widget is for.
#pragma warning disable CS0618
    /// <summary>A widget that says what can be set about it, and still has the page it drew before.</summary>
    /// <summary>A widget whose settings are what the test says.</summary>
    private sealed class Pressable : IWidgetSettings
    {
        public IReadOnlyList<WidgetOption> Options { get; init; } = [];
    }

    private sealed class DescribedWidget : IOverlayWidget, IWidgetSettings, IWidgetSettingsPage
    {
        /// <summary>False for a widget built before options could be described.</summary>
        public bool Describes { get; init; } = true;

        public bool Scan { get; private set; } = true;

        public string Refresh { get; private set; } = "normal";

        public string Threshold { get; private set; } = "high";

        public string Time { get; private set; } = "03:00";

        public bool OnlyFixable { get; private set; }

        public int PagesAsked { get; private set; }

        public string Id => "notes";

        public string Title => "Notes";

        public Control View { get; } = new TextBlock();

        public IWidgetSettings? Settings => Describes ? this : null;

        public IWidgetSettingsPage SettingsPage => this;

        public string Description => "Which images are scanned.";

        public string OptionsTitle => "Scan";

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetToggleOption
            {
                Title = "Scan images",
                Hint = "Looks for known vulnerabilities.",
                Default = true,
                Get = () => Scan,
                Set = value => Scan = value,
            },
            new WidgetChoiceOption
            {
                Title = "Refresh",
                Hint = "How often the containers are read.",
                Choices = [new("fast", "Fast"), new("normal", "Normal"), new("economical", "Economical")],
                Default = "normal",
                Get = () => Refresh,
                Set = value => Refresh = value,
            },
            new WidgetChoiceOption
            {
                Title = "Warn from",
                Hint = "The severity from which an image is reported.",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Choices = [new("low", "Low"), new("medium", "Medium"), new("high", "High"), new("critical", "Critical")],
                Default = "high",
                Get = () => Threshold,
                Set = value => Threshold = value,
            },
            new WidgetTextOption
            {
                Title = "Scan at",
                Hint = "The time of the daily scan.",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Placeholder = "hh:mm",
                IsCode = true,
                Default = "03:00",
                Get = () => Time,
                Set = value =>
                {
                    if (!TimeOnly.TryParseExact(value, "HH:mm", out _))
                    {
                        return "Enter the time as hh:mm.";
                    }

                    Time = value;
                    return null;
                },
            },
            new WidgetToggleOption
            {
                Title = "Only fixable",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Get = () => OnlyFixable,
                Set = value => OnlyFixable = value,
            },
        ];

        public Control CreateSection() => new TextBlock { Text = "the machines of the widget" };

        public Control CreateView()
        {
            PagesAsked++;
            return new TextBlock { Text = "the page the widget drew before" };
        }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
#pragma warning restore CS0618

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

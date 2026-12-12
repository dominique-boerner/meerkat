using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.Abstractions.Settings;
using Meerkat.App.Accounts;
using Meerkat.App.SettingsUi;

namespace Meerkat.Views.Tests;

/// <summary>The field a widget shows where it needs an access token.</summary>
public sealed class AccountInputTests
{
    private readonly AccountRegistry _accounts;

    public AccountInputTests()
    {
        var store = new KeepingStore();
        _accounts = new AccountRegistry(store, store);
    }

    [Fact]
    public Task TheField_OffersTheAccounts_AndStoresTheOneThatIsChosen() => Headless.Run(() =>
    {
        var gitLab = _accounts.Add("GitLab Acme", "glpat-1").Account!;
        var gitHub = _accounts.Add("GitHub", "ghp-1").Account!;
        var input = new AccountInput { Accounts = _accounts, AccountId = gitHub.Id };
        var window = Headless.Show(input);
        var choice = window.Visible<ComboBox>().Single(box => box.Name == "Choice");

        // The accounts by their names, and as the last line what adds one.
        Assert.Equal(["GitLab Acme", "GitHub", "+ New token account …"], Lines(choice));
        Assert.Equal("GitHub", Line(choice.SelectedItem));
        Assert.DoesNotContain(window.Visible<StackPanel>(), panel => panel.Name == "NewAccountForm");

        choice.SelectedIndex = 0;
        Headless.Settle();

        Assert.Equal(gitLab.Id, input.AccountId);
        window.Close();
    });

    [Fact]
    public Task NewAccount_AddsOneOnTheSpot_AndChoosesIt() => Headless.Run(() =>
    {
        var input = new AccountInput { Accounts = _accounts };
        var window = Headless.Show(input);
        var choice = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(input).OfType<ComboBox>().Single(box => box.Name == "Choice");

        // With no account to choose from, the field leads straight to adding one.
        Assert.False(choice.IsEffectivelyVisible);
        Assert.Contains("No token account yet", window.Visible<TextBlock>().Select(text => text.Text));
        window.Click(window.Visible<Button>().Single(button => button.Name == "NewAccountButton"));
        Headless.Settle();

        // The form is open, and nothing is chosen before it was filled in.
        Assert.Contains(window.Visible<StackPanel>(), panel => panel.Name == "NewAccountForm");
        Assert.Null(input.AccountId);
        var token = window.Visible<TextBox>().Single(box => box.Name == "SecretBox");
        Assert.Equal('●', token.PasswordChar);

        // What is no account says why, below the fields.
        window.Click(window.ButtonWith("Add and use"));
        Assert.Equal("Give the account a name.", window.Visible<TextBlock>().Single(text => text.Name == "Error").Text);
        Assert.Empty(_accounts.All());

        window.Visible<TextBox>().Single(box => box.Name == "NameBox").Text = "GitLab Acme";
        token.Text = "glpat-1";
        window.Click(window.ButtonWith("Add and use"));

        var added = Assert.Single(_accounts.All());
        Assert.Equal("GitLab Acme", added.Name);
        Assert.Equal("glpat-1", _accounts.ReadToken(added.Id));
        Assert.Equal(added.Id, input.AccountId);
        Assert.Equal("GitLab Acme", Line(choice.SelectedItem));

        // The form is closed, and the token is not kept in it.
        Assert.DoesNotContain(window.Visible<StackPanel>(), panel => panel.Name == "NewAccountForm");
        Assert.True(string.IsNullOrEmpty(token.Text));
        window.Close();
    });

    [Fact]
    public Task Cancel_ClosesTheForm_AndKeepsWhatWasChosen() => Headless.Run(() =>
    {
        var gitLab = _accounts.Add("GitLab Acme", "glpat-1").Account!;
        var input = new AccountInput { Accounts = _accounts, AccountId = gitLab.Id };
        var window = Headless.Show(input);
        var choice = window.Visible<ComboBox>().Single(box => box.Name == "Choice");

        choice.SelectedIndex = 1;
        Headless.Settle();
        window.Visible<TextBox>().Single(box => box.Name == "SecretBox").Text = "glpat-2";
        window.Click(window.ButtonWith("Cancel"));

        Assert.DoesNotContain(window.Visible<StackPanel>(), panel => panel.Name == "NewAccountForm");
        Assert.Equal(gitLab.Id, input.AccountId);
        Assert.Equal("GitLab Acme", Line(choice.SelectedItem));
        Assert.Single(_accounts.All());
        window.Close();
    });

    [Fact]
    public Task AnAccountThatIsRemoved_LeavesTheFieldEmpty() => Headless.Run(() =>
    {
        var gitLab = _accounts.Add("GitLab Acme", "glpat-1").Account!;
        var input = new AccountInput { Accounts = _accounts, AccountId = gitLab.Id };
        var window = Headless.Show(input);
        var choice = window.Visible<ComboBox>().Single(box => box.Name == "Choice");

        // Renamed, it is still the one that is chosen.
        _accounts.Rename(gitLab.Id, "GitLab");
        Headless.Settle();
        Assert.Equal("GitLab", Line(choice.SelectedItem));
        Assert.Equal(gitLab.Id, input.AccountId);

        _accounts.Remove(gitLab.Id);
        Headless.Settle();

        Assert.Null(input.AccountId);
        Assert.Null(choice.SelectedItem);

        // The field says why it is empty, so that nobody wonders where the account went.
        Assert.False(choice.IsEffectivelyVisible);
        Assert.Contains("The account that was used here was removed. Choose another one.", window.Visible<TextBlock>().Select(text => text.Text));
        window.Close();
    });

    [Fact]
    public Task AFieldThatIsNoLongerShown_NoLongerListensToTheAccounts() => Headless.Run(() =>
    {
        var gitLab = _accounts.Add("GitLab Acme", "glpat-1").Account!;
        var input = new AccountInput { Accounts = _accounts, AccountId = gitLab.Id };
        var window = Headless.Show(input);
        window.Close();
        Headless.Settle();

        // The page is gone: what happens to the accounts now is found when a field is shown the next time.
        _accounts.Remove(gitLab.Id);

        Assert.Equal(gitLab.Id, input.AccountId);
    });

    [Fact]
    public Task AnOptionForAnAccount_IsDrawnAsTheField_AndStoresWhatIsChosen() => Headless.Run(() =>
    {
        var gitLab = _accounts.Add("GitLab Acme", "glpat-1").Account!;
        var settings = new SignedIn();
        var window = Headless.Show(new WidgetOptionsView { DataContext = new WidgetOptionsViewModel(settings, _accounts) });

        var row = window.Visible<SettingRow>().Single();
        Assert.Equal("Account", row.Title);
        var choice = window.Visible<ComboBox>().Single(box => box.Name == "Choice");
        Assert.Equal(["GitLab Acme", "+ New token account …"], Lines(choice));

        choice.SelectedIndex = 0;
        Headless.Settle();
        Assert.Equal(gitLab.Id, settings.AccountId);

        // Removed on the page Accounts, the account is gone from the widget as well.
        _accounts.Remove(gitLab.Id);
        Headless.Settle();
        Assert.Null(settings.AccountId);
        window.Close();
    });

    [Fact]
    public Task TheField_OffersOnlyAccountsOfTheKindThatIsAskedFor() => Headless.Run(() =>
    {
        _accounts.Add("GitHub personal", "ghp-1");
        var registry = _accounts.Add(new AccountDraft { Name = "Registry Acme", Kind = AccountKind.UsernameAndPassword, Ids = ["ci-deploy"], Secret = "secret" }).Account!;
        var input = new AccountInput { Accounts = _accounts, Kind = AccountKind.UsernameAndPassword };
        var window = Headless.Show(input);
        var choice = window.Visible<ComboBox>().Single(box => box.Name == "Choice");

        Assert.Equal(["Registry Acme", "+ New username-and-password account …"], Lines(choice));

        // The form asks for what this kind has, and adds an account of it.
        choice.SelectedIndex = 1;
        Headless.Settle();
        Assert.Contains("New username-and-password account", window.Visible<TextBlock>().Select(text => text.Text));
        Assert.Contains("Username", window.Visible<TextBlock>().Select(text => text.Text));
        Assert.Contains("Password", window.Visible<TextBlock>().Select(text => text.Text));
        window.Visible<TextBox>().Single(box => box.Name == "NameBox").Text = "Registry Beta";
        window.Click(window.ButtonWith("Add and use"));
        Assert.Equal("Enter the user name.", window.Visible<TextBlock>().Single(text => text.Name == "Error").Text);

        window.Visible<TextBox>().Single(box => box.Name == "IdBox1").Text = "ci-beta";
        window.Visible<TextBox>().Single(box => box.Name == "SecretBox").Text = "a pass phrase";
        window.Click(window.ButtonWith("Add and use"));

        var added = _accounts.Find(input.AccountId)!;
        Assert.NotEqual(registry.Id, added.Id);
        Assert.Equal((AccountKind.UsernameAndPassword, "ci-beta"), (added.Kind, added.Ids[0]));
        Assert.Equal("a pass phrase", _accounts.Read(added.Id)!.Secret);

        // An account of another kind that was stored here is none this field can use.
        input.AccountId = _accounts.All(AccountKind.Token)[0].Id;
        _accounts.Rename(registry.Id, "Registry");
        Headless.Settle();
        Assert.Null(input.AccountId);
        window.Close();
    });

    [Fact]
    public Task AnIdThePluginCallsOptional_MayBeLeftEmpty() => Headless.Run(() =>
    {
        var input = new AccountInput
        {
            Accounts = _accounts,
            Kind = AccountKind.KeyFile,
            IdLabels = ["Issuer ID", "Key ID"],
            OptionalIdLabels = [" Issuer ID "],
        };
        var window = Headless.Show(input);
        window.Click(window.Visible<Button>().Single(button => button.Name == "NewAccountButton"));
        Headless.Settle();

        var texts = window.Visible<TextBlock>().Select(text => text.Text).ToList();
        Assert.Contains("Issuer ID (optional)", texts);
        Assert.Contains("Key ID", texts);

        // The ID that is not optional is still asked for.
        window.Visible<TextBox>().Single(box => box.Name == "NameBox").Text = "My own key";
        input.UseKeyFile("AuthKey_2X9R4HXF52.p8", "-----BEGIN PRIVATE KEY-----\nMIGT\n-----END PRIVATE KEY-----\n");
        window.Click(window.ButtonWith("Add and use"));
        Assert.Equal("Enter the Key ID.", window.Visible<TextBlock>().Single(text => text.Name == "Error").Text);

        window.Visible<TextBox>().Single(box => box.Name == "IdBox2").Text = "2X9R4HXF52";
        window.Click(window.ButtonWith("Add and use"));

        var credentials = _accounts.Read(input.AccountId)!;
        Assert.Equal((string.Empty, "2X9R4HXF52"), (credentials.Id(0), credentials.Id(1)));
        Assert.Equal(["Issuer ID", "Key ID"], _accounts.Find(input.AccountId)!.IdLabels);
        window.Close();
    });

    [Fact]
    public Task AKeyFile_IsAddedWithTheIdsThePluginNames() => Headless.Run(() =>
    {
        var input = new AccountInput { Accounts = _accounts, Kind = AccountKind.KeyFile, IdLabels = ["Issuer ID", "Key ID"] };
        var window = Headless.Show(input);
        Assert.Contains("No key file account yet", window.Visible<TextBlock>().Select(text => text.Text));
        window.Click(window.Visible<Button>().Single(button => button.Name == "NewAccountButton"));
        Headless.Settle();

        // The IDs are called what the plugin calls them, and no secret is typed: a file is chosen.
        var texts = window.Visible<TextBlock>().Select(text => text.Text).ToList();
        Assert.Contains("Issuer ID", texts);
        Assert.Contains("Key ID", texts);
        Assert.Contains("No file chosen", texts);
        Assert.Contains("Meerkat stores the content. You can delete or move the file afterwards.", texts);
        Assert.DoesNotContain(window.Visible<TextBox>(), box => box.Name == "SecretBox");

        window.Visible<TextBox>().Single(box => box.Name == "NameBox").Text = "App Store Connect";
        window.Visible<TextBox>().Single(box => box.Name == "IdBox1").Text = "69a6de78-03db-47e3";
        window.Click(window.ButtonWith("Add and use"));
        Assert.Equal("Enter the Key ID.", window.Visible<TextBlock>().Single(text => text.Name == "Error").Text);

        window.Visible<TextBox>().Single(box => box.Name == "IdBox2").Text = "2X9R4HXF52";
        window.Click(window.ButtonWith("Add and use"));
        Assert.Equal("Choose the key file.", window.Visible<TextBlock>().Single(text => text.Name == "Error").Text);

        input.UseKeyFile("AuthKey_2X9R4HXF52.p8", "-----BEGIN PRIVATE KEY-----\nMIGT\n-----END PRIVATE KEY-----\n");
        Headless.Settle();
        Assert.Equal("AuthKey_2X9R4HXF52.p8", window.Visible<TextBlock>().Single(text => text.Name == "KeyFileName").Text);
        window.Click(window.ButtonWith("Add and use"));

        var added = _accounts.Find(input.AccountId)!;
        Assert.Equal(AccountKind.KeyFile, added.Kind);
        Assert.Equal(["Issuer ID", "Key ID"], added.IdLabels);
        var credentials = _accounts.Read(added.Id)!;
        Assert.Equal(("69a6de78-03db-47e3", "2X9R4HXF52"), (credentials.Id(0), credentials.Id(1)));
        Assert.StartsWith("-----BEGIN PRIVATE KEY-----", credentials.Secret, StringComparison.Ordinal);
        window.Close();
    });

    [Fact]
    public Task TheField_SaysWhoGetsTheAccount_AndWhenItsSecretIsGone() => Headless.Run(() =>
    {
        var store = new KeepingStore();
        var registry = new AccountRegistry(store, store);
        var account = registry.Add("GitHub personal", "ghp-1").Account!;
        var apps = new Meerkat.App.Overlay.MeerkatApps(
            new Meerkat.App.Overlay.WidgetReports(new Meerkat.App.Diagnostics.ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-tests", "accounts.log"))),
            new Meerkat.App.Diagnostics.ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-tests", "accounts.log")),
            accounts: registry);

        // What belongs to Meerkat gets the account without a word; a plugin is named.
        var own = new AccountInput { Accounts = apps.For(Meerkat.App.Overlay.MeerkatApps.BuiltIn).Accounts, AccountId = account.Id };
        var window = Headless.Show(own);
        Assert.DoesNotContain(window.Visible<TextBlock>(), text => text.Name is "Notice" or "MissingSecret" or "Removed");
        window.Close();

        var plugin = apps.For("Kubernetes").Accounts;
        var input = new AccountInput { Accounts = plugin, AccountId = account.Id };
        window = Headless.Show(input);
        Assert.Equal(
            "Kubernetes gets this account's token. Choose one only for a plugin you trust with it.",
            window.Visible<TextBlock>().Single(text => text.Name == "Notice").Text);

        // The plugin says that it uses the account, under its own name.
        plugin.Uses([account.Id]);
        Assert.Equal(["Kubernetes"], registry.UsedBy(account.Id));

        store.Delete($"account/{account.Id}");
        registry.Rename(account.Id, "GitHub");
        Headless.Settle();
        Assert.Equal(
            "The secret of this account is missing from your system's keyring. Enter it again on the page Accounts.",
            window.Visible<TextBlock>().Single(text => text.Name == "MissingSecret").Text);
        window.Close();
    });

    [Fact]
    public Task TheField_ShowsEachOfItsStates() => Headless.Run(() =>
    {
        var store = new KeepingStore();
        var registry = new AccountRegistry(store, store);
        var log = new Meerkat.App.Diagnostics.ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-tests", "accounts.log"));
        var apps = new Meerkat.App.Overlay.MeerkatApps(new Meerkat.App.Overlay.WidgetReports(log), log, accounts: registry);
        var plugin = apps.For("Kubernetes").Accounts;
        string? shown = null;
        registry.ShowRequested += (_, id) => shown = id;

        // 4. No account of the kind: the field leads straight to adding one, and says above which kind it asks for.
        var input = new AccountInput { Accounts = plugin, Purpose = "Kubernetes needs a token to read your clusters." };
        var window = Headless.Show(new Border { Padding = new Avalonia.Thickness(16), Child = input }, width: 460, height: 420);
        Assert.Equal(("Account", "Token"), (Text(window, "Label"), Text(window, "KindName")));
        Assert.Contains(window.Visible<Border>(), border => border.Name == "NoAccount");
        Picture(window, "4-no-account");

        // 5. A new account, in a frame of its own below the field.
        window.Click(window.Visible<Button>().Single(button => button.Name == "NewAccountButton"));
        Headless.Settle();
        Assert.Equal("The account also appears under Accounts.", Text(window, "Also"));
        Assert.Null(Text(window, "Purpose"));
        Picture(window, "5-new-account");
        window.Click(window.ButtonWith("Cancel"));

        // 1. Nothing chosen: what the account is needed for stands below the field.
        var gitHub = registry.Add("GitHub personal", "ghp-1").Account!;
        var gitLab = registry.Add("GitLab Acme, read only", "glpat-1").Account!;
        registry.Add(new AccountDraft { Name = "Registry Acme", Kind = AccountKind.UsernameAndPassword, Ids = ["ci"], Secret = "secret" });
        Headless.Settle();
        Assert.Equal("Kubernetes needs a token to read your clusters.", Text(window, "Purpose"));
        Assert.DoesNotContain(window.Visible<Border>(), border => border.Name is "NoticeBox" or "MissingSecretBox");
        Picture(window, "1-nothing-chosen");

        // 7. Chosen for a plugin: a box says who gets the account. What it is needed for is said no longer.
        input.AccountId = gitLab.Id;
        Headless.Settle();
        Assert.Null(Text(window, "Purpose"));
        Assert.Contains(window.Visible<Border>(), border => border.Name == "NoticeBox");
        Assert.Equal("Kubernetes gets this account's token. Choose one only for a plugin you trust with it.", Text(window, "Notice"));
        Picture(window, "7-plugin");

        // 3. Open: the accounts of the kind, the one that is chosen with a tick, and last what adds one.
        var choice = window.Visible<ComboBox>().Single(box => box.Name == "Choice");
        Assert.Equal(["GitHub personal", "GitLab Acme, read only", "+ New token account …"], Lines(choice));
        choice.IsDropDownOpen = true;
        Headless.Settle();
        var ticks = choice.GetLogicalDescendants().OfType<Avalonia.Controls.Shapes.Path>().Count(path => path.Name == "Tick");
        Assert.Equal(1, ticks);
        choice.IsDropDownOpen = false;
        Headless.Settle();

        // 8. The keyring lost the secret: a box says so, and "Enter again …" opens the page Accounts at this account.
        store.Delete(store.Keys.Single(key => store.Read(key) == "glpat-1"));
        input.AccountId = gitHub.Id;
        input.AccountId = gitLab.Id;
        Headless.Settle();
        Assert.Equal("The secret of this account is missing from your system's keyring.", Text(window, "MissingSecret"));
        window.Click(window.Visible<Button>().Single(button => button.Name == "EnterAgainButton"));
        Assert.Equal(gitLab.Id, shown);
        Picture(window, "8-secret-missing");

        // 6. The account was removed: the field is empty, framed in red, and says why.
        registry.Remove(gitLab.Id);
        Headless.Settle();
        Assert.Null(input.AccountId);
        Assert.Equal("The account that was used here was removed. Choose another one.", Text(window, "Removed"));
        Assert.Null(Text(window, "Purpose"));
        Assert.DoesNotContain(window.Visible<Border>(), border => border.Name is "NoticeBox" or "MissingSecretBox");
        Picture(window, "6-removed");

        // 2. Chosen again: nothing is said about what was removed any more.
        input.AccountId = gitHub.Id;
        Headless.Settle();
        Assert.Null(Text(window, "Removed"));
        Picture(window, "2-chosen");
        window.Close();

        // Where nothing opens the page, the field says where the secret is entered instead of offering to.
        var alone = new AccountRegistry(store, store);
        var lost = alone.All().Single(account => account.Id == gitHub.Id);
        store.Delete(store.Keys.Single(key => store.Read(key) == "ghp-1"));
        var second = Headless.Show(new AccountInput { Accounts = alone, AccountId = lost.Id, Label = string.Empty });
        Assert.Equal("The secret of this account is missing from your system's keyring. Enter it again on the page Accounts.", Text(second, "MissingSecret"));
        Assert.DoesNotContain(second.Visible<Button>(), button => button.Name == "EnterAgainButton");

        // Beside a title of its own, the field has no line above it.
        Assert.DoesNotContain(second.Visible<TextBlock>(), text => text.Name is "Label" or "KindName");
        second.Close();
    });

    // The text of a line of the field, or null while it is not shown.
    private static string? Text(Window window, string name) => window.Visible<TextBlock>().SingleOrDefault(text => text.Name == name)?.Text;

    // Set MEERKAT_PICTURES to a folder to see what the tests see.
    private static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            Headless.Settle();
            using var file = File.Create(Path.Combine(folder, $"account-input-{name}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private static string[] Lines(ComboBox choice) => [.. choice.Items.Select(entry => Line(entry) ?? string.Empty)];

    // A line is a record of the field itself, which says what it shows through its title.
    private static string? Line(object? entry) => entry?.GetType().GetProperty("Title")?.GetValue(entry) as string;

    private sealed class SignedIn : IWidgetSettings
    {
        public string? AccountId { get; private set; }

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetAccountOption { Title = "Account", Hint = "The access token the deployments are read with.", Get = () => AccountId, Set = id => AccountId = id },
        ];
    }

    /// <summary>Keeps what it is given, so that an account has a token.</summary>
    private sealed class KeepingStore : IWidgetSettingsStore, IWidgetSecretStore
    {
        private readonly Dictionary<string, object> _settings = [];
        private readonly Dictionary<string, string> _secrets = [];

        public IReadOnlyList<string> Keys => [.. _secrets.Keys];

        public T Load<T>(string widgetId)
            where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

        public void Save<T>(string widgetId, T settings)
            where T : class => _settings[widgetId] = settings;

        public string? Read(string key) => _secrets.GetValueOrDefault(key);

        public void Write(string key, string secret) => _secrets[key] = secret;

        public void Delete(string key) => _secrets.Remove(key);
    }
}

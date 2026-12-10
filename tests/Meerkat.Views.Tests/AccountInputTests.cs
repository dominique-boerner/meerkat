using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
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
        Assert.Equal(["GitLab Acme", "GitHub", "New account …"], Lines(choice));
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
        var choice = window.Visible<ComboBox>().Single(box => box.Name == "Choice");
        Assert.Equal(["New account …"], Lines(choice));
        Assert.Null(choice.SelectedItem);

        choice.SelectedIndex = 0;
        Headless.Settle();

        // The form is open, and nothing is chosen before it was filled in.
        Assert.Contains(window.Visible<StackPanel>(), panel => panel.Name == "NewAccountForm");
        Assert.Null(input.AccountId);
        var token = window.Visible<TextBox>().Single(box => box.Name == "TokenBox");
        Assert.Equal('●', token.PasswordChar);

        // What is no account says why, below the fields.
        window.Click(window.ButtonWith("Add account"));
        Assert.Equal("Give the account a name.", window.Visible<TextBlock>().Single(text => text.Name == "Error").Text);
        Assert.Empty(_accounts.All());

        window.Visible<TextBox>().Single(box => box.Name == "NameBox").Text = "GitLab Acme";
        token.Text = "glpat-1";
        window.Click(window.ButtonWith("Add account"));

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
        window.Visible<TextBox>().Single(box => box.Name == "TokenBox").Text = "glpat-2";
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
        Assert.Equal(["New account …"], Lines(choice));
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
        Assert.Equal(["GitLab Acme", "New account …"], Lines(choice));

        choice.SelectedIndex = 0;
        Headless.Settle();
        Assert.Equal(gitLab.Id, settings.AccountId);

        // Removed on the page Accounts, the account is gone from the widget as well.
        _accounts.Remove(gitLab.Id);
        Headless.Settle();
        Assert.Null(settings.AccountId);
        window.Close();
    });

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

        public T Load<T>(string widgetId)
            where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

        public void Save<T>(string widgetId, T settings)
            where T : class => _settings[widgetId] = settings;

        public string? Read(string key) => _secrets.GetValueOrDefault(key);

        public void Write(string key, string secret) => _secrets[key] = secret;

        public void Delete(string key) => _secrets.Remove(key);
    }
}

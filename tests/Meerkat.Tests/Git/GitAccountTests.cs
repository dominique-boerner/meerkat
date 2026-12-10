using Meerkat.App.Accounts;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Git.ViewModels;

namespace Meerkat.Tests.Git;

/// <summary>The Git widget signs in with an account of the user instead of a token of its own.</summary>
public sealed class GitAccountTests
{
    private readonly FakeGitProviderFactory _factory = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly AccountRegistry _accounts;
    private readonly GitSettingsSource _source;

    public GitAccountTests()
    {
        _accounts = new AccountRegistry(_settingsStore, _secrets);
        _source = new GitSettingsSource(_settingsStore, _secrets, _accounts);
    }

    [Fact]
    public void ATokenStoredBeforeThereWereAccounts_BecomesAnAccountTheWidgetSignsInWith()
    {
        // As an earlier version left it, and as "secret-tool store" leaves it: under the name of the connection, with a line break.
        _settingsStore.Save(GitWidget.WidgetId, new GitWidgetSettings { ServerUrl = "https://git.example.com" });
        _secrets.Write("git/gitlab/git.example.com", "glpat-old\n");

        var settings = _source.Current;

        var account = Assert.Single(_accounts.All());
        Assert.Equal("GitLab (git.example.com)", account.Name);

        // The page Accounts says that Git uses it.
        Assert.Equal(["Git"], _accounts.UsedBy(account.Id));
        Assert.Equal(account.Id, settings.BoundAccountId);
        Assert.Equal("glpat-old", _source.ReadToken(settings));

        // The token lives in one place from now on, and the settings say which account it is.
        Assert.Equal([$"account/{account.Id}"], _secrets.Secrets.Keys);
        Assert.Equal(account.Id, _settingsStore.Load<GitWidgetSettings>(GitWidget.WidgetId).AccountId);

        // Read again, nothing is taken over a second time.
        Assert.Same(settings, _source.Current);
        Assert.Single(_accounts.All());
    }

    [Fact]
    public void ATokenThatIsTakenOver_GetsANameNoOtherAccountHas()
    {
        _accounts.Add("GitHub (github.com)", "ghp-other");
        _settingsStore.Save(GitWidget.WidgetId, new GitWidgetSettings { Provider = GitProviderKind.GitHub, ServerUrl = GitWidgetSettings.DefaultGitHubUrl });
        _secrets.Write("git/github/github.com", "ghp-old");

        var settings = _source.Current;

        Assert.Equal(["GitHub (github.com)", "GitHub (github.com) #2"], _accounts.All().Select(account => account.Name));
        Assert.Equal("ghp-old", _source.ReadToken(settings));
    }

    [Fact]
    public void WithoutAccounts_ATokenUnderTheNameOfTheConnectionStillSignsIn()
    {
        var source = new GitSettingsSource(_settingsStore, _secrets);
        _secrets.Write("git/gitlab/gitlab.com", "glpat-old");

        Assert.Equal("glpat-old", source.ReadToken(source.Current));
        Assert.Null(source.Current.AccountId);
        Assert.Equal(["git/gitlab/gitlab.com"], _secrets.Secrets.Keys);
    }

    [Fact]
    public async Task AnAccountChosenForOneServer_IsNotSentToAnother()
    {
        var account = _accounts.Add("GitLab", "glpat-1").Account!;
        var page = new GitSettingsPageViewModel(_source, _factory) { AccountId = account.Id };
        await page.Connection;
        Assert.Equal("glpat-1", _source.ReadToken(page.ToSettings()));
        var told = new List<string?>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        // An account belongs to no server, so the widget remembers which one it was chosen for.
        page.ServerUrl = "https://other.example.com";

        Assert.Null(page.AccountId);
        Assert.Contains(nameof(GitSettingsPageViewModel.AccountId), told);
        Assert.False(page.HasStoredToken);
        Assert.Null(_source.ReadToken(page.ToSettings()));
        await page.TestConnectionCommand.ExecuteAsync(null);
        Assert.Equal("Choose an account first.", page.ConnectionStatus);
        Assert.Null(_factory.Tokens[^1]);

        // Nor to the other provider.
        page.ServerUrl = GitWidgetSettings.DefaultGitLabUrl;
        Assert.Equal(account.Id, page.AccountId);
        page.IsGitHub = true;
        Assert.Null(page.AccountId);
        Assert.Null(_source.ReadToken(page.ToSettings()));

        // Chosen again, it is chosen for where the widget goes now.
        page.AccountId = account.Id;
        await page.Connection;
        Assert.Equal("git/github/github.com", page.ToSettings().AccountChosenFor);
        Assert.Equal("glpat-1", _factory.Tokens[^1]);
    }

    [Fact]
    public async Task AnAccountThatIsRemoved_LeavesTheWidgetWithoutAccess_AndItSaysSo()
    {
        var account = _accounts.Add("GitLab", "glpat-1").Account!;
        _settingsStore.Save(GitWidget.WidgetId, new GitWidgetSettings { AccountId = account.Id, AccountChosenFor = "git/gitlab/gitlab.com" });
        var widget = new GitWidgetViewModel(_factory, _source, new FakeOverlayState(), new FakeOverlayCommands(), TimeProvider.System);
        widget.Start();
        await widget.RefreshAsync(CancellationToken.None);
        Assert.Null(widget.Failure);

        _accounts.Remove(account.Id);
        await widget.RefreshAsync(CancellationToken.None);
        await widget.StopAsync();

        Assert.NotNull(widget.Failure);
        Assert.Equal("Connect GitLab", widget.Failure.Title);
        Assert.Equal("Choose an account in the settings to see your pipelines and reviews.", widget.Failure.Message);

        // The button below it says what there is to do in the settings.
        Assert.Equal("Choose account", widget.Failure.SettingsLabel);
        Assert.True(widget.Failure.CanOpenSettings);
    }

    [Fact]
    public async Task SigningOut_LetsGoOfTheAccount_WhichStays()
    {
        var account = _accounts.Add("GitLab", "glpat-1").Account!;
        var page = new GitSettingsPageViewModel(_source, _factory) { AccountId = account.Id };
        await page.Connection;

        page.SignOutCommand.Execute(null);

        Assert.Null(page.AccountId);
        Assert.Null(page.ToSettings().AccountId);
        Assert.False(page.HasStoredToken);
        _source.Update(page.ToSettings());
        Assert.Empty(_accounts.UsedBy(account.Id));
        Assert.Equal(GitConnectionState.NotConnected, page.ConnectionState);
        Assert.Equal("glpat-1", _accounts.ReadToken(account.Id));
    }
}

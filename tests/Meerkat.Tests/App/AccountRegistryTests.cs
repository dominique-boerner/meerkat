using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.App.Accounts;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.Tests.Git;

namespace Meerkat.Tests.App;

/// <summary>The accounts the user enters once, and what a widget or plugin gets of them.</summary>
public sealed class AccountRegistryTests
{
    private readonly ReloadingStore _store = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly AccountRegistry _accounts;
    private int _changes;

    public AccountRegistryTests()
    {
        _accounts = new AccountRegistry(_store, _secrets);
        _accounts.Changed += (_, _) => _changes++;
    }

    [Fact]
    public void AnAccount_KeepsItsNameInTheSettings_AndItsTokenInTheSecretStore()
    {
        var result = _accounts.Add("  GitLab Acme, read only ", " glpat-123 ");

        Assert.True(result.Succeeded);
        var account = Assert.Single(_accounts.All());
        Assert.Equal(result.Account, account);
        Assert.Equal("GitLab Acme, read only", account.Name);
        Assert.Equal("glpat-123", _accounts.ReadToken(account.Id));
        Assert.Equal(1, _changes);

        // The settings file names the account and nothing of its token.
        var stored = Assert.Single(_store.Load<AccountSettings>(AccountRegistry.SettingsId).Accounts);
        Assert.Equal(account.Id, stored.Id);
        Assert.Equal("glpat-123", _secrets.Secrets[$"account/{account.Id}"]);
        Assert.DoesNotContain("glpat", System.Text.Json.JsonSerializer.Serialize(stored));
    }

    [Theory]
    [InlineData("", "glpat-123", "Give the account a name.")]
    [InlineData("   ", "glpat-123", "Give the account a name.")]
    [InlineData("GitLab", "", "Enter the access token.")]
    [InlineData("GitLab", "two words", "This is no access token: it holds a blank or a character a token cannot have.")]
    [InlineData("GitLab", "line\nbreak", "This is no access token: it holds a blank or a character a token cannot have.")]
    public void WhatIsNoAccount_IsNotAdded_AndSaysWhy(string name, string token, string expected)
    {
        var result = _accounts.Add(name, token);

        Assert.False(result.Succeeded);
        Assert.Equal(expected, result.Error);
        Assert.Empty(_accounts.All());
        Assert.Empty(_secrets.Secrets);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void TwoAccounts_CannotHaveTheSameName()
    {
        _accounts.Add("GitLab", "glpat-1");

        var second = _accounts.Add("gitlab", "glpat-2");

        Assert.Equal("Another account has this name already.", second.Error);
        Assert.Single(_accounts.All());
        Assert.Single(_secrets.Secrets);
    }

    [Fact]
    public void ARenewedToken_IsTheTokenOfEverythingThatUsesTheAccount()
    {
        var account = _accounts.Add("GitLab", "glpat-old").Account!;
        _changes = 0;

        Assert.Null(_accounts.RenewToken(account.Id, "glpat-new"));

        Assert.Equal("glpat-new", _accounts.ReadToken(account.Id));
        Assert.Equal(1, _changes);

        // What is no token leaves the one that is there.
        Assert.Equal("Enter the access token.", _accounts.RenewToken(account.Id, " "));
        Assert.Equal("glpat-new", _accounts.ReadToken(account.Id));
        Assert.Equal("This account is no longer there.", _accounts.RenewToken("gone", "glpat-x"));
    }

    [Fact]
    public void ARenamedAccount_KeepsItsIdAndItsToken()
    {
        var account = _accounts.Add("GitLab", "glpat-1").Account!;
        _accounts.Add("GitHub", "ghp-1");

        Assert.Null(_accounts.Rename(account.Id, "GitLab Acme"));

        Assert.Equal("GitLab Acme", _accounts.Find(account.Id)?.Name);
        Assert.Equal("glpat-1", _accounts.ReadToken(account.Id));

        // Its own name in other letters is no other account; the name of another one is.
        Assert.Null(_accounts.Rename(account.Id, "gitlab acme"));
        Assert.Equal("Another account has this name already.", _accounts.Rename(account.Id, "GitHub"));
        Assert.Equal("Give the account a name.", _accounts.Rename(account.Id, ""));
    }

    [Fact]
    public void ARemovedAccount_IsGoneWithItsToken()
    {
        var account = _accounts.Add("GitLab", "glpat-1").Account!;
        _changes = 0;

        _accounts.Remove(account.Id);

        Assert.Empty(_accounts.All());
        Assert.Null(_accounts.Find(account.Id));
        Assert.Null(_accounts.ReadToken(account.Id));
        Assert.Empty(_secrets.Secrets);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void ATokenWhoseAccountTheSettingsNoLongerName_IsHandedToNobody()
    {
        var account = _accounts.Add("GitLab", "glpat-1").Account!;

        // The file was edited by hand: the account is gone from it, its token is still in the secret store.
        _store.Replace(AccountRegistry.SettingsId, new AccountSettings());
        _changes = 0;
        _store.Reload();

        Assert.Equal(1, _changes);
        Assert.Empty(_accounts.All());
        Assert.Null(_accounts.ReadToken(account.Id));
        Assert.Null(_accounts.ReadToken(null));
    }

    [Fact]
    public void WhatTheSettingsFileHoldsThatIsNoAccount_IsLeftOut()
    {
        _store.Replace(AccountRegistry.SettingsId, new AccountSettings
        {
            Accounts =
            [
                new StoredAccount { Id = "a", Name = "GitLab" },
                new StoredAccount { Id = "a", Name = "The same id again" },
                new StoredAccount { Id = "b", Name = " " },
                new StoredAccount { Id = "", Name = "No id" },
            ],
        });

        Assert.Equal([new Account("a", "GitLab")], _accounts.All());
    }

    [Fact]
    public void ASecretStoreThatFails_AddsNoAccount_AndReadsNoToken()
    {
        var accounts = new AccountRegistry(_store, new Broken());

        var result = accounts.Add("GitLab", "glpat-1");

        Assert.Equal("The keyring of your system did not take the token: The keyring is locked.", result.Error);
        Assert.Empty(accounts.All());

        // An account whose token cannot be read has none, which is said where it is used.
        _store.Replace(AccountRegistry.SettingsId, new AccountSettings { Accounts = [new StoredAccount { Id = "a", Name = "GitLab" }] });
        _store.Reload();
        Assert.Null(accounts.ReadToken("a"));
        accounts.Remove("a");
        Assert.Empty(accounts.All());
    }

    [Fact]
    public void EveryPlugin_ReachesTheSameAccountsThroughItsApp()
    {
        var errorLog = new ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-tests", Guid.NewGuid().ToString("N"), "error.log"));
        var apps = new MeerkatApps(new WidgetReports(errorLog), errorLog, accounts: _accounts);
        var account = apps.For("Acme.Deploys").Accounts.Add("GitLab", "glpat-1").Account!;

        var seen = apps.For(MeerkatApps.BuiltIn).Accounts;

        Assert.Equal([account], seen.All());
        Assert.Equal("glpat-1", seen.ReadToken(account.Id));

        // Where nothing keeps accounts, there are none and none is taken.
        var without = new MeerkatApps(new WidgetReports(errorLog), errorLog).For("Acme.Deploys").Accounts;
        Assert.Empty(without.All());
        Assert.Null(without.ReadToken(account.Id));
        Assert.False(without.Add("GitLab", "glpat-1").Succeeded);
    }

    /// <summary>A settings store whose file can be edited from outside.</summary>
    private sealed class ReloadingStore : IWidgetSettingsStore
    {
        private readonly Dictionary<string, object> _values = [];

        public event EventHandler? Reloaded;

        public T Load<T>(string widgetId)
            where T : class, new() => _values.TryGetValue(widgetId, out var value) ? (T)value : new T();

        public void Save<T>(string widgetId, T settings)
            where T : class => _values[widgetId] = settings;

        public void Replace(string widgetId, object settings) => _values[widgetId] = settings;

        public void Reload() => Reloaded?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Broken : IWidgetSecretStore
    {
        public string? Read(string key) => throw new InvalidOperationException("The keyring is locked.");

        public void Write(string key, string secret) => throw new InvalidOperationException("The keyring is locked.");

        public void Delete(string key) => throw new InvalidOperationException("The keyring is locked.");
    }
}

using Meerkat.App.Accounts;
using Meerkat.App.SettingsUi;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;

namespace Meerkat.Tests.App;

/// <summary>The page of the settings on which access tokens are entered once.</summary>
public sealed class AccountsPageTests
{
    private readonly InMemorySecretStore _secrets = new();
    private readonly AccountRegistry _registry;

    public AccountsPageTests() => _registry = new AccountRegistry(new InMemoryWidgetSettingsStore(), _secrets);

    [Fact]
    public void Page_FollowsWhatHappensToTheAccountsElsewhere_AndKeepsWhatIsTypedInARow()
    {
        var gitLab = _registry.Add("GitLab", "glpat-1").Account!;
        var page = new AccountsPageViewModel(_registry);
        var row = Assert.Single(page.Accounts);
        row.RenewTokenCommand.Execute(null);
        row.NewToken = "glpat-2";

        // The field of a widget adds an account while the page is open.
        var gitHub = _registry.Add("GitHub", "ghp-1").Account!;

        Assert.Equal([gitLab.Id, gitHub.Id], page.Accounts.Select(account => account.Id));
        Assert.Same(row, page.Accounts[0]);
        Assert.True(row.IsRenewingToken);
        Assert.Equal("glpat-2", row.NewToken);

        _registry.Rename(gitHub.Id, "GitHub, private");
        _registry.Remove(gitLab.Id);

        var left = Assert.Single(page.Accounts);
        Assert.Equal("GitHub, private", left.Name);
        Assert.True(page.HasAccounts);
    }

    [Fact]
    public void ARow_DoesOneThingAtATime_AndForgetsWhatWasTypedForTheLast()
    {
        var gitLab = _registry.Add("GitLab", "glpat-1").Account!;
        var row = Assert.Single(new AccountsPageViewModel(_registry).Accounts);
        Assert.True(row.IsIdle);

        row.RenewTokenCommand.Execute(null);
        row.NewToken = "two words";
        row.ConfirmTokenCommand.Execute(null);

        // What is no token stays in the field with what is wrong with it, and the stored one stays.
        Assert.True(row.IsRenewingToken);
        Assert.True(row.HasError);
        Assert.Equal("glpat-1", _registry.ReadToken(gitLab.Id));

        // Typing on takes back what was said about the last attempt.
        row.NewToken = "glpat-2";
        Assert.False(row.HasError);

        row.RenameCommand.Execute(null);

        Assert.True(row.IsRenaming);
        Assert.Equal("GitLab", row.NewName);
        Assert.Equal(string.Empty, row.NewToken);

        row.CancelCommand.Execute(null);
        Assert.True(row.IsIdle);
        Assert.Equal("glpat-1", _registry.ReadToken(gitLab.Id));
    }

    [Fact]
    public void WhatIsTypedForANewAccount_IsGoneOnceItIsAddedOrGivenUp()
    {
        var page = new AccountsPageViewModel(_registry);
        Assert.False(page.HasAccounts);

        page.AddCommand.Execute(null);
        page.NewName = "GitLab";
        page.NewToken = "glpat-1";
        page.CancelAddCommand.Execute(null);

        Assert.False(page.IsAdding);
        Assert.Equal(string.Empty, page.NewToken);
        Assert.Empty(_registry.All());

        page.AddCommand.Execute(null);
        Assert.Equal(string.Empty, page.NewName);
        page.NewName = "GitLab";
        page.NewToken = "glpat-1";
        page.ConfirmAddCommand.Execute(null);

        Assert.False(page.IsAdding);
        Assert.Equal(string.Empty, page.NewToken);
        Assert.Equal("GitLab", Assert.Single(page.Accounts).Name);
        Assert.True(page.Accounts[0].HasToken);
    }
}

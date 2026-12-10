using Meerkat.Abstractions.Accounts;
using Meerkat.App.Accounts;
using Meerkat.App.SettingsUi;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;

namespace Meerkat.Tests.App;

/// <summary>The page Accounts: sign-in details of four kinds are entered once, renewed, renamed and removed there.</summary>
public sealed class AccountsPageTests
{
    private readonly InMemoryWidgetSettingsStore _settings = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly AccountRegistry _registry;

    public AccountsPageTests() => _registry = new AccountRegistry(_settings, _secrets);

    [Fact]
    public void AnAccountIsAdded_FirstItsKind_ThenItsFields()
    {
        var page = new AccountsPageViewModel(_registry);
        Assert.True(page.ShowsEmpty);
        Assert.False(page.ShowsAdd);
        Assert.Equal(
            [("Token", "GitHub, GitLab, plugin lists"), ("Username and password", "Docker registries"), ("ID and secret", "Cloudflare Access"), ("Key file", "App Store Connect (.p8)")],
            page.Kinds.Select(kind => (kind.Title, kind.Examples)));

        page.AddCommand.Execute(null);
        Assert.True(page.IsChoosingKind);
        Assert.False(page.ShowsEmpty);
        Assert.Equal([true, false, false, false], page.Kinds.Select(kind => kind.IsChosen));

        page.Kinds[1].ChooseCommand.Execute(null);
        Assert.Equal([false, true, false, false], page.Kinds.Select(kind => kind.IsChosen));
        page.NextCommand.Execute(null);

        Assert.True(page.IsEntering);
        Assert.Equal("New account · Username and password", page.NewTitle);
        Assert.Equal("Password", page.NewSecretLabel);
        Assert.Equal(["Username"], page.NewIds.Select(id => id.Label));

        page.NewName = "Registry Acme";
        page.NewIds[0].Value = "ci-deploy";
        page.NewSecret = "a pass phrase";
        page.ConfirmAddCommand.Execute(null);

        Assert.False(page.IsAdding);
        Assert.True(page.ShowsAdd);
        Assert.Equal(string.Empty, page.NewSecret);
        var row = Assert.Single(page.Accounts);
        Assert.Equal("Registry Acme", row.Name);
        Assert.Equal("Username and password · ci-deploy · password stored", row.Detail);
        var credentials = _registry.Read(row.Id)!;
        Assert.Equal((AccountKind.UsernameAndPassword, "a pass phrase", "ci-deploy"), (credentials.Kind, credentials.Secret, credentials.Id(0)));

        // The secret is in the keyring, and nothing of it in the settings.
        Assert.Equal("a pass phrase", Assert.Single(_secrets.Secrets).Value);
        Assert.DoesNotContain("pass phrase", System.Text.Json.JsonSerializer.Serialize(_settings.Load<AccountSettings>(AccountRegistry.SettingsId)));
    }

    [Fact]
    public void EachKind_SaysInItsRowWhatIsNoSecret()
    {
        _registry.Add("GitHub personal", "ghp-1");
        _registry.Add(new AccountDraft { Name = "Cloudflare Access", Kind = AccountKind.IdAndSecret, Ids = ["8c1e4a7d0b2f.access"], Secret = "cf-secret" });
        _registry.Add(new AccountDraft
        {
            Name = "App Store Connect",
            Kind = AccountKind.KeyFile,
            Ids = ["69a6de78-03db-47e3", "2X9R4HXF52"],
            IdLabels = ["Issuer ID", "Key ID"],
            Secret = "-----BEGIN PRIVATE KEY-----\nMIGT\n-----END PRIVATE KEY-----\n",
        });

        var page = new AccountsPageViewModel(_registry);

        Assert.Equal(
            ["Token · stored", "ID and secret · ID 8c1e4a7d… · secret stored", "Key file · Issuer 69a6de78… · Key 2X9R4HXF52 · file stored"],
            page.Accounts.Select(row => row.Detail));
        Assert.Equal("-----BEGIN PRIVATE KEY-----\nMIGT\n-----END PRIVATE KEY-----", _registry.Read(page.Accounts[2].Id)!.Secret);

        // A token is what ReadToken gives; the secret of another kind is not handed out as one.
        Assert.Equal("ghp-1", _registry.ReadToken(page.Accounts[0].Id));
        Assert.Null(_registry.ReadToken(page.Accounts[1].Id));
        Assert.Equal(["App Store Connect"], _registry.All(AccountKind.KeyFile).Select(account => account.Name));
    }

    [Fact]
    public void WhatIsWrong_IsSaidBelowEachField_OnceTheAccountIsToBeAdded()
    {
        _registry.Add("GitHub personal", "ghp-1");
        var page = new AccountsPageViewModel(_registry);
        page.AddCommand.Execute(null);
        page.NextCommand.Execute(null);
        page.NewName = "github personal";

        page.ConfirmAddCommand.Execute(null);

        Assert.True(page.IsEntering);
        Assert.Equal("Another account has this name already.", page.NameError);
        Assert.Equal("Enter the access token.", page.SecretError);

        // Typed over, a field no longer says what was wrong with what stood in it.
        page.NewName = "GitHub work";
        Assert.False(page.HasNameError);
        Assert.True(page.HasSecretError);
        page.NewSecret = "two words";
        page.ConfirmAddCommand.Execute(null);
        Assert.Equal("This is no access token: it holds a blank or a character a token cannot have.", page.SecretError);

        // Back at the kind, nothing of what was typed is taken along.
        page.BackToKindCommand.Execute(null);
        Assert.True(page.IsChoosingKind);
        Assert.Equal((string.Empty, string.Empty, false), (page.NewName, page.NewSecret, page.HasSecretError));

        page.Kinds[2].ChooseCommand.Execute(null);
        page.NextCommand.Execute(null);
        page.NewName = "Cloudflare Access";
        page.ConfirmAddCommand.Execute(null);
        Assert.Equal(("Enter the ID.", "Enter the secret."), (page.NewIds[0].Error, page.SecretError));
        Assert.Single(page.Accounts);
    }

    [Fact]
    public void AKeyFile_IsTakenByItsContent_AndItsIdsMayBeLeftOut()
    {
        var page = new AccountsPageViewModel(_registry);
        page.AddCommand.Execute(null);
        page.Kinds[3].ChooseCommand.Execute(null);
        page.NextCommand.Execute(null);
        Assert.True(page.IsKeyFile);
        Assert.Equal(["First ID (optional)", "Second ID (optional)"], page.NewIds.Select(id => id.Label));
        Assert.Equal("No file chosen", page.NewKeyFileName);
        page.NewName = "App Store Connect";

        page.ConfirmAddCommand.Execute(null);
        Assert.Equal("Choose the key file.", page.SecretError);

        // What does not fit the keyring of every system is refused, with how much there is and how much fits.
        page.SetKeyFile("big.pem", new string('A', AccountRegistry.MaxKeyFileLength + 1));
        Assert.False(page.HasSecretError);
        page.ConfirmAddCommand.Execute(null);
        Assert.Equal("This file is too large to keep in the keyring of your system: it has 1201 characters, and 1200 fit.", page.SecretError);

        page.SetKeyFile("AuthKey_2X9R4HXF52.p8", "-----BEGIN PRIVATE KEY-----\r\nMIGT\r\n-----END PRIVATE KEY-----\r\n");
        Assert.Equal("AuthKey_2X9R4HXF52.p8", page.NewKeyFileName);
        page.NewIds[1].Value = " 2X9R4HXF52 ";
        page.ConfirmAddCommand.Execute(null);

        var row = Assert.Single(page.Accounts);
        Assert.Equal("Key file · Second 2X9R4HXF52 · file stored", row.Detail);
        Assert.Equal(["", "2X9R4HXF52"], _registry.Read(row.Id)!.Ids);
        Assert.Equal("No file chosen", page.NewKeyFileName);
    }

    [Fact]
    public void Renewing_AsksForTheSecretAnew_AndLeavesWhatIsNoSecretUnlessItIsChanged()
    {
        var account = _registry.Add(new AccountDraft { Name = "Registry Acme", Kind = AccountKind.UsernameAndPassword, Ids = ["ci-deploy"], Secret = "old" }).Account!;
        var page = new AccountsPageViewModel(_registry);
        var row = page.Accounts[0];
        var told = 0;
        _registry.Changed += (_, _) => told++;

        row.RenewCommand.Execute(null);
        Assert.True(row.IsRenewing);
        Assert.Equal("New password", row.NewSecretLabel);
        Assert.Equal(("Username", "ci-deploy"), (row.Ids[0].Label, row.Ids[0].Value));

        // The password that is stored is never loaded into the page.
        Assert.Equal(string.Empty, row.NewSecret);
        row.ConfirmRenewCommand.Execute(null);
        Assert.Equal("Enter the password.", row.SecretError);
        Assert.True(row.IsRenewing);

        row.NewSecret = "new";
        row.ConfirmRenewCommand.Execute(null);
        Assert.True(row.IsIdle);
        Assert.Equal(1, told);
        Assert.Equal(("new", "ci-deploy"), (_registry.Read(account.Id)!.Secret, _registry.Read(account.Id)!.Id(0)));

        // What is no secret is changed in the same place, and given up with Cancel.
        row.RenewCommand.Execute(null);
        row.Ids[0].Value = "someone-else";
        row.CancelCommand.Execute(null);
        Assert.Equal("ci-deploy", row.Ids[0].Value);
        row.RenewCommand.Execute(null);
        row.Ids[0].Value = "ci-release";
        row.NewSecret = "newer";
        row.ConfirmRenewCommand.Execute(null);
        Assert.Equal("Username and password · ci-release · password stored", row.Detail);
        Assert.Equal("ci-release", _registry.Read(account.Id)!.Id(0));
    }

    [Fact]
    public void ARow_SaysWhoUsesTheAccount_AndRemovingNamesWhoLosesAccess()
    {
        var account = _registry.Add("GitLab Acme, read only", "glpat-1").Account!;
        var other = _registry.Add("GitHub personal", "ghp-1").Account!;
        var page = new AccountsPageViewModel(_registry);
        var row = page.Accounts[0];
        Assert.Equal("Token · stored", row.Detail);

        row.RemoveCommand.Execute(null);
        Assert.Equal("Remove “GitLab Acme, read only”?", row.RemovalQuestion);
        Assert.Equal("Nothing is known to use it. Its secret is deleted from your system's keyring.", row.RemovalConsequence);
        row.CancelCommand.Execute(null);

        // What uses an account says so, and the rows follow at once.
        _registry.Uses([account.Id], "Git");
        Assert.Equal("Token · stored · used by Git", row.Detail);
        Assert.Equal("Git uses it and will lose access until you choose another account.", row.RemovalConsequence);
        _registry.SetUses("Acme.Ai/", "AI", [account.Id, other.Id, null, "gone"]);
        Assert.Equal("Token · stored · used by Git, AI", row.Detail);
        Assert.Equal("Git and AI use it and will lose access until you choose another account.", row.RemovalConsequence);
        Assert.Equal("Token · stored · used by AI", page.Accounts[1].Detail);

        // What is asked when it is shown counts as well, as the options of the widgets are.
        _registry.AddUses(() => [("Certificates", other.Id), ("Certificates", null)]);
        page.Refresh();
        Assert.Equal("Token · stored · used by AI, Certificates", page.Accounts[1].Detail);

        // Saying it again changes nothing, and saying nothing takes it back.
        var told = 0;
        _registry.UsesChanged += (_, _) => told++;
        _registry.Uses([account.Id], "Git");
        Assert.Equal(0, told);
        _registry.Uses([], "Git");
        Assert.Equal(1, told);
        Assert.Equal("Token · stored · used by AI", row.Detail);

        row.RemoveCommand.Execute(null);
        row.ConfirmRemovalCommand.Execute(null);
        Assert.Equal(["GitHub personal"], page.Accounts.Select(account => account.Name));
        Assert.Null(_registry.Read(account.Id));
    }

    [Fact]
    public void AnAccountWhoseSecretIsGone_SaysSo_AndIsEnteredAgain()
    {
        var account = _registry.Add(new AccountDraft { Name = "Cloudflare Access", Kind = AccountKind.IdAndSecret, Ids = ["8c1e.access"], Secret = "cf-secret" }).Account!;
        _registry.Uses([account.Id], "Services");
        _secrets.Delete($"account/{account.Id}");

        var row = new AccountsPageViewModel(_registry).Accounts[0];

        Assert.True(row.IsMissing);
        Assert.False(row.CanRenew);
        Assert.Equal("ID and secret · ID 8c1e.access · used by Services", row.Detail);
        Assert.Equal("The secret is no longer in your system's keyring. Services can't sign in.", row.MissingText);

        // "Enter again" is what renewing is.
        row.RenewCommand.Execute(null);
        row.NewSecret = "cf-secret-2";
        row.ConfirmRenewCommand.Execute(null);

        Assert.False(row.IsMissing);
        Assert.True(row.CanRenew);
        Assert.Equal("ID and secret · ID 8c1e.access · secret stored · used by Services", row.Detail);
    }

    [Fact]
    public void Renaming_KeepsTheAccountForWhateverUsesIt()
    {
        var account = _registry.Add("GitLab", "glpat-1").Account!;
        _registry.Add("GitHub", "ghp-1");
        var page = new AccountsPageViewModel(_registry);
        var row = page.Accounts[0];

        row.RenameCommand.Execute(null);
        Assert.Equal("GitLab", row.NewName);
        row.NewName = "github";
        row.ConfirmRenameCommand.Execute(null);
        Assert.Equal("Another account has this name already.", row.NameError);
        Assert.True(row.IsRenaming);

        row.NewName = " GitLab Acme ";
        Assert.False(row.HasNameError);
        row.ConfirmRenameCommand.Execute(null);

        Assert.True(row.IsIdle);
        Assert.Equal("GitLab Acme", row.Name);
        Assert.Same(row, page.Accounts[0]);
        Assert.Equal("glpat-1", _registry.ReadToken(account.Id));
    }

    [Fact]
    public void AnAccountFromBeforeThereWereKinds_IsAToken()
    {
        var store = new InMemoryWidgetSettingsStore();
        store.Save(AccountRegistry.SettingsId, System.Text.Json.JsonSerializer.Deserialize<AccountSettings>("""{"Accounts":[{"Id":"a1","Name":"GitHub (github.com)"}]}""")!);
        _secrets.Write("account/a1", "ghp-1");

        var registry = new AccountRegistry(store, _secrets);

        var account = Assert.Single(registry.All());
        Assert.Equal((AccountKind.Token, 0), (account.Kind, account.Ids.Count));
        Assert.Equal("ghp-1", registry.ReadToken("a1"));
        Assert.Contains("\"Kind\":\"Token\"", System.Text.Json.JsonSerializer.Serialize(store.Load<AccountSettings>(AccountRegistry.SettingsId)), StringComparison.Ordinal);
    }
}

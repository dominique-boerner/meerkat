namespace Meerkat.Abstractions.Accounts;

/// <summary>What an account holds. The kind says which fields it has; it says nothing about the service the account is for.</summary>
public enum AccountKind
{
    /// <summary>One access token, as GitLab, GitHub and most web APIs take.</summary>
    Token,

    /// <summary>A user name and a password, as a registry of images takes.</summary>
    UsernameAndPassword,

    /// <summary>An ID that is no secret and the secret that belongs to it, as a service token of Cloudflare Access is.</summary>
    IdAndSecret,

    /// <summary>The content of a key file and up to two IDs that go with it, as App Store Connect asks for.</summary>
    KeyFile,
}

/// <summary>What the kinds of accounts are called, for whoever shows them.</summary>
public static class AccountKinds
{
    /// <summary>Every kind, in the order they are offered.</summary>
    public static IReadOnlyList<AccountKind> All { get; } =
        [AccountKind.Token, AccountKind.UsernameAndPassword, AccountKind.IdAndSecret, AccountKind.KeyFile];

    /// <summary>The name of the kind: "Token", "Username and password", "ID and secret" or "Key file".</summary>
    public static string Title(AccountKind kind) => kind switch
    {
        AccountKind.UsernameAndPassword => "Username and password",
        AccountKind.IdAndSecret => "ID and secret",
        AccountKind.KeyFile => "Key file",
        _ => "Token",
    };

    /// <summary>What the secret of the kind is called: "Token", "Password", "Secret" or "Key file".</summary>
    public static string SecretLabel(AccountKind kind) => kind switch
    {
        AccountKind.UsernameAndPassword => "Password",
        AccountKind.IdAndSecret => "Secret",
        AccountKind.KeyFile => "Key file",
        _ => "Token",
    };

    /// <summary>
    /// What the fields that are no secret are called where nobody named them: none for a token,
    /// "Username", "ID", and "First ID" and "Second ID" for a key file.
    /// </summary>
    public static IReadOnlyList<string> IdLabels(AccountKind kind) => kind switch
    {
        AccountKind.UsernameAndPassword => ["Username"],
        AccountKind.IdAndSecret => ["ID"],
        AccountKind.KeyFile => ["First ID", "Second ID"],
        _ => [],
    };
}

/// <summary>
/// An account the user entered on the page Accounts of the settings: a name, and sign-in details of
/// one <see cref="Kind"/>. A widget keeps the <see cref="Id"/> of the account it was given, never the
/// secret, so that a secret that was renewed is the new one everywhere.
/// </summary>
/// <param name="Id">Identifies the account for as long as it exists; it stays when the account is renamed.</param>
/// <param name="Name">What the user called it, such as "GitLab Acme, read only".</param>
public sealed record Account(string Id, string Name)
{
    /// <summary>Which fields the account has.</summary>
    public AccountKind Kind { get; init; }

    /// <summary>What of the account is no secret: the user name, the ID, or the IDs of a key file. Empty for a token.</summary>
    public IReadOnlyList<string> Ids { get; init; } = [];

    /// <summary>What each of the <see cref="Ids"/> is called, such as "Issuer ID" and "Key ID".</summary>
    public IReadOnlyList<string> IdLabels { get; init; } = [];

    /// <summary>Two accounts are the same if everything about them is, the IDs one by one.</summary>
    public bool Equals(Account? other) =>
        other is not null
        && Id == other.Id
        && Name == other.Name
        && Kind == other.Kind
        && Ids.SequenceEqual(other.Ids)
        && IdLabels.SequenceEqual(other.IdLabels);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Name, Kind);
}

/// <summary>The sign-in details of an account, as they are read when they are needed.</summary>
/// <param name="Kind">Which fields there are.</param>
/// <param name="Secret">The token, the password, the secret, or the content of the key file.</param>
/// <param name="Ids">What is no secret, in the order of <see cref="Account.IdLabels"/>; an ID the user left out is empty.</param>
public sealed record AccountCredentials(AccountKind Kind, string Secret, IReadOnlyList<string> Ids)
{
    /// <summary>The ID at this place, or an empty text where the account has none there.</summary>
    public string Id(int index) => index >= 0 && index < Ids.Count ? Ids[index] : string.Empty;
}

/// <summary>An account that is about to be added.</summary>
public sealed record AccountDraft
{
    /// <summary>What the account is called. No two accounts have the same name.</summary>
    public required string Name { get; init; }

    /// <summary>Which fields it has.</summary>
    public AccountKind Kind { get; init; }

    /// <summary>The token, the password, the secret, or the content of the key file. It goes to the secret store and nowhere else.</summary>
    public required string Secret { get; init; }

    /// <summary>The user name, the ID, or the IDs of a key file.</summary>
    public IReadOnlyList<string> Ids { get; init; } = [];

    /// <summary>What the IDs are called; left out, they are called as <see cref="AccountKinds.IdLabels"/> says.</summary>
    public IReadOnlyList<string> IdLabels { get; init; } = [];
}

/// <summary>How adding an account went: the account, or why there is none.</summary>
/// <param name="Account">The account that was added; null when nothing was added.</param>
/// <param name="Error">Why nothing was added, in words for the user; null when it worked.</param>
public sealed record AccountAddResult(Account? Account, string? Error)
{
    /// <summary>True if the account was added.</summary>
    public bool Succeeded => Account is not null;

    /// <summary>The result for an account that was added.</summary>
    public static AccountAddResult Added(Account account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new AccountAddResult(account, null);
    }

    /// <summary>The result for an account that was not added, with the reason for the user.</summary>
    public static AccountAddResult Failed(string error) => new(null, error);
}

/// <summary>
/// The accounts of the user, for whatever needs to sign in somewhere. The user enters sign-in details
/// once, on the page Accounts, and chooses the account wherever one is needed; show
/// <see cref="AccountInput"/> or describe a <see cref="WidgetAccountOption"/> for that, and say which
/// <see cref="AccountKind"/> is needed. An account is not bound to a server: where its secret is sent
/// is up to whoever uses it. Call everything here on the UI thread.
/// </summary>
public interface IMeerkatAccounts
{
    /// <summary>Raised when an account was added, renamed or removed, or its sign-in details were renewed.</summary>
    event EventHandler? Changed;

    /// <summary>The accounts, in the order the user entered them.</summary>
    IReadOnlyList<Account> All();

    /// <summary>The accounts of one kind.</summary>
    IReadOnlyList<Account> All(AccountKind kind) => [.. All().Where(account => account.Kind == kind)];

    /// <summary>The account with this id; null if there is none, such as after the user removed it.</summary>
    Account? Find(string? id) => id is null ? null : All().FirstOrDefault(account => account.Id == id);

    /// <summary>
    /// The sign-in details of the account, with the secret read from the secret store of the system.
    /// Null if the account is gone or the store holds nothing for it; say then that access is missing,
    /// and where to choose an account. Read them when they are needed instead of keeping them, so that
    /// what was renewed is used at once.
    /// </summary>
    AccountCredentials? Read(string? accountId);

    /// <summary>The token of an account of the kind <see cref="AccountKind.Token"/>; null for any other kind, and where <see cref="Read"/> is null.</summary>
    string? ReadToken(string? accountId) => Read(accountId) is { Kind: AccountKind.Token } credentials ? credentials.Secret : null;

    /// <summary>False if the secret store of the system holds nothing for the account, such as after Meerkat was installed anew.</summary>
    bool HasSecret(string? accountId) => Read(accountId) is not null;

    /// <summary>
    /// Adds an account. <see cref="AccountInput"/> calls it for "New account …"; a widget calls it to
    /// hand over sign-in details it used to keep for itself.
    /// </summary>
    AccountAddResult Add(AccountDraft draft);

    /// <summary>Adds an account of the kind <see cref="AccountKind.Token"/>.</summary>
    AccountAddResult Add(string name, string token) => Add(new AccountDraft { Name = name, Secret = token });

    /// <summary>
    /// Says which accounts are in use, so that the page Accounts shows it and names who loses access
    /// before one is removed. Call it when the widget starts and whenever the account it uses changes;
    /// each call replaces what the last one said. A <see cref="WidgetAccountOption"/> needs no call:
    /// the shell reads it.
    /// </summary>
    /// <param name="accountIds">The <see cref="Account.Id"/> of each account in use; null and unknown ids count as none.</param>
    /// <param name="by">What the user knows the user of the accounts as, such as the title of a widget; left out, the name of the plugin.</param>
    void Uses(IEnumerable<string?> accountIds, string? by = null)
    {
    }

    /// <summary>
    /// The name of the plugin that gets the sign-in details of an account chosen here, for the field
    /// to say so; null for what belongs to Meerkat itself.
    /// </summary>
    string? Recipient => null;

    /// <summary>True where <see cref="Show"/> opens the page Accounts; the field offers "Enter again …" then.</summary>
    bool CanShow => false;

    /// <summary>
    /// Opens the page Accounts of the settings at this account, for the user to enter its secret again
    /// where the keyring no longer holds it. Nothing of the account is changed by the call itself.
    /// </summary>
    void Show(string accountId)
    {
    }
}

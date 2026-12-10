namespace Meerkat.Abstractions.Accounts;

/// <summary>
/// An account the user entered on the page Accounts of the settings: a name and an access token. A
/// widget keeps the <see cref="Id"/> of the account it was given, never the token, so that a token
/// that was renewed is the new one everywhere.
/// </summary>
/// <param name="Id">Identifies the account for as long as it exists; it stays when the account is renamed.</param>
/// <param name="Name">What the user called it, such as "GitLab Acme, read only".</param>
public sealed record Account(string Id, string Name);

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
/// The accounts of the user, for whatever needs an access token. The user enters a token once, on the
/// page Accounts, and chooses the account wherever one is needed; show <see cref="AccountInput"/> or
/// describe a <see cref="WidgetAccountOption"/> for that. An account is not bound to a server: where
/// its token is sent is up to whoever uses it. Call everything here on the UI thread.
/// </summary>
public interface IMeerkatAccounts
{
    /// <summary>Raised when an account was added, renamed or removed, or its token was renewed.</summary>
    event EventHandler? Changed;

    /// <summary>The accounts, in the order the user entered them.</summary>
    IReadOnlyList<Account> All();

    /// <summary>The account with this id; null if there is none, such as after the user removed it.</summary>
    Account? Find(string? id) => id is null ? null : All().FirstOrDefault(account => account.Id == id);

    /// <summary>
    /// The token of the account, read from the secret store of the system. Null if the account is gone
    /// or the store holds nothing for it; say then that access is missing, and where to choose an
    /// account. Read it when it is needed instead of keeping it, so that a renewed token is used at once.
    /// </summary>
    string? ReadToken(string? accountId);

    /// <summary>
    /// Adds an account. <see cref="AccountInput"/> calls it for "New account …"; a widget calls it to
    /// hand over a token it used to keep for itself.
    /// </summary>
    /// <param name="name">What the account is called. No two accounts have the same name.</param>
    /// <param name="token">The access token, which goes to the secret store and nowhere else.</param>
    AccountAddResult Add(string name, string token);
}

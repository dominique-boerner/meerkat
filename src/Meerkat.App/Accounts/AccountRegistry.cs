using System.Text.Json.Serialization;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;

namespace Meerkat.App.Accounts;

/// <summary>An account as the settings file holds it: its name, and the id its token is kept under.</summary>
public sealed class StoredAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    /// <summary>Under this key the token is kept in the secret store, never in the settings file.</summary>
    [JsonIgnore]
    public string SecretKey => $"account/{Id}";
}

public sealed class AccountSettings
{
    public List<StoredAccount> Accounts { get; set; } = [];
}

/// <summary>
/// The accounts the user entered, for everything that needs an access token: a name each in the
/// settings file, and the token in the secret store of the system. Entered once here, a token is
/// renewed once here as well, and whatever uses the account has the new one at once.
/// </summary>
public sealed class AccountRegistry : IMeerkatAccounts
{
    public const string SettingsId = "accounts";

    /// <summary>More than any name needs, and little enough to fit a row.</summary>
    public const int MaxNameLength = 80;

    private readonly IWidgetSettingsStore _store;
    private readonly IWidgetSecretStore _secrets;
    private AccountSettings? _current;

    public AccountRegistry(IWidgetSettingsStore store, IWidgetSecretStore secrets)
    {
        _store = store;
        _secrets = secrets;

        // The settings file may have been edited: an account may be gone, or called something else.
        store.Reloaded += (_, _) =>
        {
            _current = null;
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Changed;

    private List<StoredAccount> Stored => (_current ??= Load()).Accounts;

    public IReadOnlyList<Account> All() => [.. Stored.Select(account => new Account(account.Id, account.Name))];

    public Account? Find(string? id) =>
        id is not null && Stored.FirstOrDefault(account => account.Id == id) is { } account ? new Account(account.Id, account.Name) : null;

    public string? ReadToken(string? accountId)
    {
        if (accountId is null || Stored.FirstOrDefault(account => account.Id == accountId) is not { } account)
        {
            return null;
        }

        try
        {
            return _secrets.Read(account.SecretKey) is { Length: > 0 } token ? token : null;
        }
        catch (Exception)
        {
            // Every system has a store of its own, and each fails in its own way. No token is no access, which is said where it is used.
            return null;
        }
    }

    /// <summary>Whether the secret store holds a token for the account.</summary>
    public bool HasToken(string accountId) => ReadToken(accountId) is not null;

    public AccountAddResult Add(string name, string token)
    {
        if (CheckName(name, exceptId: null) is { } nameError)
        {
            return AccountAddResult.Failed(nameError);
        }

        var account = new StoredAccount { Name = name.Trim() };
        if (Keep(account, token) is { } tokenError)
        {
            return AccountAddResult.Failed(tokenError);
        }

        Stored.Add(account);
        Persist();
        return AccountAddResult.Added(new Account(account.Id, account.Name));
    }

    /// <summary>Calls the account something else; whatever uses it keeps using it.</summary>
    /// <returns>What is wrong with the name, in words for the user; null once it is renamed.</returns>
    public string? Rename(string accountId, string name)
    {
        if (Stored.FirstOrDefault(account => account.Id == accountId) is not { } account)
        {
            return "This account is no longer there.";
        }

        if (CheckName(name, accountId) is { } error)
        {
            return error;
        }

        account.Name = name.Trim();
        Persist();
        return null;
    }

    /// <summary>Puts a new token in the place of the one that ran out, for everything that uses the account.</summary>
    /// <returns>What is wrong with the token, in words for the user; null once it is kept.</returns>
    public string? RenewToken(string accountId, string token)
    {
        if (Stored.FirstOrDefault(account => account.Id == accountId) is not { } account)
        {
            return "This account is no longer there.";
        }

        if (Keep(account, token) is { } error)
        {
            return error;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return null;
    }

    /// <summary>Removes the account and its token. Whatever used it finds none from now on.</summary>
    public void Remove(string accountId)
    {
        if (Stored.FirstOrDefault(account => account.Id == accountId) is not { } account)
        {
            return;
        }

        try
        {
            _secrets.Delete(account.SecretKey);
        }
        catch (Exception)
        {
            // The account goes all the same: a token nothing names any more is not handed to anyone.
        }

        Stored.Remove(account);
        Persist();
    }

    /// <summary>Whether the text can be sent as a token: something visible, without a blank or a line break in it.</summary>
    public static bool IsToken(string? text) => text is { Length: > 0 and <= 4096 } && text.All(character => character is > ' ' and <= '~');

    private AccountSettings Load()
    {
        var loaded = _store.Load<AccountSettings>(SettingsId);

        // The settings file may have been edited by hand: what has no id or no name is no account, and an id counts once.
        loaded.Accounts = [.. (loaded.Accounts ?? [])
            .Where(account => account is not null && !string.IsNullOrWhiteSpace(account.Id) && !string.IsNullOrWhiteSpace(account.Name))
            .DistinctBy(account => account.Id)];
        return loaded;
    }

    private string? CheckName(string? name, string? exceptId)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return "Give the account a name.";
        }

        if (trimmed.Length > MaxNameLength)
        {
            return $"A name has at most {MaxNameLength} characters.";
        }

        return Stored.Any(account => account.Id != exceptId && string.Equals(account.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            ? "Another account has this name already."
            : null;
    }

    private string? Keep(StoredAccount account, string? token)
    {
        var trimmed = token?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return "Enter the access token.";
        }

        if (!IsToken(trimmed))
        {
            return "This is no access token: it holds a blank or a character a token cannot have.";
        }

        try
        {
            _secrets.Write(account.SecretKey, trimmed);
            return null;
        }
        catch (Exception exception)
        {
            return $"The keyring of your system did not take the token: {exception.Message}";
        }
    }

    private void Persist()
    {
        _store.Save(SettingsId, _current ?? new AccountSettings());
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

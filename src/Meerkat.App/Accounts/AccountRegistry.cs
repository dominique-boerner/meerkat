using System.Globalization;
using System.Text.Json.Serialization;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;

namespace Meerkat.App.Accounts;

/// <summary>An account as the settings file holds it: its name, its kind and what of it is no secret.</summary>
public sealed class StoredAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    /// <summary>Which fields the account has. An account from before there were kinds has none written down and is a token.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AccountKind>))]
    public AccountKind Kind { get; set; }

    /// <summary>The user name, the ID, or the IDs of a key file. None of them is a secret.</summary>
    public List<string> Ids { get; set; } = [];

    /// <summary>What each of the IDs is called.</summary>
    public List<string> IdLabels { get; set; } = [];

    /// <summary>Under this key the secret is kept in the secret store, never in the settings file.</summary>
    [JsonIgnore]
    public string SecretKey => $"account/{Id}";
}

public sealed class AccountSettings
{
    public List<StoredAccount> Accounts { get; set; } = [];
}

/// <summary>The fields of an account, for saying where something is wrong.</summary>
public enum AccountField
{
    Name,
    FirstId,
    SecondId,
    Secret,
}

/// <summary>What is wrong with an account that was entered, and at which field.</summary>
public sealed record AccountProblem(AccountField Field, string Message);

/// <summary>
/// The accounts the user entered, for everything that signs in somewhere: a name, a kind and what is
/// no secret in the settings file, and the secret in the secret store of the system. Entered once
/// here, sign-in details are renewed once here as well, and whatever uses the account has the new
/// ones at once.
/// </summary>
public sealed class AccountRegistry : IMeerkatAccounts
{
    public const string SettingsId = "accounts";

    /// <summary>More than any name needs, and little enough to fit a row.</summary>
    public const int MaxNameLength = 80;

    /// <summary>More than any user name or ID needs.</summary>
    public const int MaxIdLength = 200;

    /// <summary>
    /// What a key file may hold. The Credential Manager of Windows keeps 2560 bytes for an entry, which
    /// are 1280 characters as Meerkat writes them; the same holds on every system, so that an account is
    /// not one that only some computers can keep.
    /// </summary>
    public const int MaxKeyFileLength = 1200;

    private readonly IWidgetSettingsStore _store;
    private readonly IWidgetSecretStore _secrets;
    private readonly Dictionary<string, (string By, HashSet<string> Ids)> _uses = [];
    private readonly List<Func<IEnumerable<(string By, string? AccountId)>>> _useSources = [];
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

    /// <summary>Raised when something said that it uses other accounts than before.</summary>
    public event EventHandler? UsesChanged;

    /// <summary>Raised with the id of an account when something asks for the page Accounts to be opened at it.</summary>
    public event EventHandler<string>? ShowRequested;

    /// <summary>True once something opens the page when asked to, which is what the shell does.</summary>
    public bool CanShow => ShowRequested is not null;

    public void Show(string accountId) => ShowRequested?.Invoke(this, accountId);

    private List<StoredAccount> Stored => (_current ??= Load()).Accounts;

    public IReadOnlyList<Account> All() => [.. Stored.Select(ToAccount)];

    public IReadOnlyList<Account> All(AccountKind kind) => [.. Stored.Where(account => account.Kind == kind).Select(ToAccount)];

    public Account? Find(string? id) => Get(id) is { } account ? ToAccount(account) : null;

    public AccountCredentials? Read(string? accountId)
    {
        if (Get(accountId) is not { } account)
        {
            return null;
        }

        try
        {
            return _secrets.Read(account.SecretKey) is { Length: > 0 } secret ? new AccountCredentials(account.Kind, secret, [.. account.Ids]) : null;
        }
        catch (Exception)
        {
            // Every system has a store of its own, and each fails in its own way. No secret is no access, which is said where it is used.
            return null;
        }
    }

    public string? ReadToken(string? accountId) => Read(accountId) is { Kind: AccountKind.Token } credentials ? credentials.Secret : null;

    /// <summary>Whether the secret store holds the secret of the account.</summary>
    public bool HasSecret(string? accountId) => Read(accountId) is not null;

    public AccountAddResult Add(AccountDraft draft) =>
        TryAdd(draft, out var problem) is { } account ? AccountAddResult.Added(account) : AccountAddResult.Failed(problem!.Message);

    public AccountAddResult Add(string name, string token) => Add(new AccountDraft { Name = name, Secret = token });

    /// <summary>Everything that is wrong with an account that is about to be added, one for each field; empty if it can be added.</summary>
    public IReadOnlyList<AccountProblem> Check(AccountDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var labels = Labels(draft.Kind, draft.IdLabels);
        var account = new StoredAccount { Kind = draft.Kind, Ids = Fitted(draft.Ids, labels.Count), IdLabels = [.. labels] };
        return [.. ((AccountProblem?[])[CheckName(draft.Name, exceptId: null), .. CheckEachId(account), CheckSecret(draft.Kind, draft.Secret).Problem]).OfType<AccountProblem>()];
    }

    /// <summary>Adds the account, or says what is wrong with it and at which field.</summary>
    public Account? TryAdd(AccountDraft draft, out AccountProblem? problem)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var labels = Labels(draft.Kind, draft.IdLabels);
        var account = new StoredAccount
        {
            Name = draft.Name?.Trim() ?? string.Empty,
            Kind = draft.Kind,
            Ids = Fitted(draft.Ids, labels.Count),
            IdLabels = [.. labels],
        };
        problem = CheckName(draft.Name, exceptId: null) ?? CheckIds(account) ?? Keep(account, draft.Secret);
        if (problem is not null)
        {
            return null;
        }

        Stored.Add(account);
        Persist();
        return ToAccount(account);
    }

    /// <summary>Calls the account something else; whatever uses it keeps using it.</summary>
    /// <returns>What is wrong with the name, in words for the user; null once it is renamed.</returns>
    public string? Rename(string accountId, string name)
    {
        if (Get(accountId) is not { } account)
        {
            return Gone;
        }

        if (CheckName(name, accountId) is { } problem)
        {
            return problem.Message;
        }

        account.Name = name.Trim();
        Persist();
        return null;
    }

    /// <summary>
    /// Puts new sign-in details in the place of the ones that ran out, for everything that uses the
    /// account. What is no secret stays as it is unless it is given anew.
    /// </summary>
    /// <param name="secret">The new token, password, secret or content of the key file.</param>
    /// <param name="ids">The user name, the ID, or the IDs of a key file; null leaves them as they are.</param>
    /// <returns>What is wrong and at which field; null once it is kept.</returns>
    public AccountProblem? Renew(string accountId, string secret, IReadOnlyList<string>? ids = null)
    {
        if (Get(accountId) is not { } account)
        {
            return new AccountProblem(AccountField.Secret, Gone);
        }

        var renewed = new StoredAccount
        {
            Id = account.Id,
            Name = account.Name,
            Kind = account.Kind,
            Ids = ids is null ? account.Ids : Fitted(ids, account.IdLabels.Count),
            IdLabels = account.IdLabels,
        };
        if ((CheckIds(renewed) ?? Keep(renewed, secret)) is { } problem)
        {
            return problem;
        }

        account.Ids = renewed.Ids;
        Persist();
        return null;
    }

    /// <summary>Puts a new token in the place of the one that ran out.</summary>
    /// <returns>What is wrong with the token, in words for the user; null once it is kept.</returns>
    public string? RenewToken(string accountId, string token) => Renew(accountId, token)?.Message;

    /// <summary>Removes the account and its secret. Whatever used it finds none from now on.</summary>
    public void Remove(string accountId)
    {
        if (Get(accountId) is not { } account)
        {
            return;
        }

        try
        {
            _secrets.Delete(account.SecretKey);
        }
        catch (Exception)
        {
            // The account goes all the same: a secret nothing names any more is not handed to anyone.
        }

        Stored.Remove(account);
        Persist();
    }

    public void Uses(IEnumerable<string?> accountIds, string? by = null)
    {
        if (by is { Length: > 0 })
        {
            SetUses(by, by, accountIds);
        }
    }

    /// <summary>Takes down which accounts something uses; what it said before no longer holds.</summary>
    /// <param name="key">Tells one user of accounts from another.</param>
    /// <param name="by">What the user knows it as: "Git", or the name of a plugin.</param>
    public void SetUses(string key, string by, IEnumerable<string?> accountIds)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        var ids = accountIds.OfType<string>().ToHashSet();
        if (_uses.TryGetValue(key, out var known) ? known.By == by && known.Ids.SetEquals(ids) : ids.Count == 0)
        {
            return;
        }

        if (ids.Count == 0)
        {
            _uses.Remove(key);
        }
        else
        {
            _uses[key] = (by, ids);
        }

        UsesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds something that is asked which accounts are in use whenever that is shown, such as the options of the widgets.</summary>
    public void AddUses(Func<IEnumerable<(string By, string? AccountId)>> source) => _useSources.Add(source);

    /// <summary>Who uses the account, as far as it was said: "Git", "AI".</summary>
    public IReadOnlyList<string> UsedBy(string accountId)
    {
        var told = _uses.Values.Where(use => use.Ids.Contains(accountId)).Select(use => use.By);
        var asked = _useSources.SelectMany(Ask).Where(use => use.AccountId == accountId).Select(use => use.By);
        return [.. told.Concat(asked).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Whether the text can be sent as a token: something visible, without a blank or a line break in it.</summary>
    public static bool IsToken(string? text) => text is { Length: > 0 and <= 4096 } && text.All(character => character is > ' ' and <= '~');

    private const string Gone = "This account is no longer there.";

    private static IEnumerable<(string By, string? AccountId)> Ask(Func<IEnumerable<(string By, string? AccountId)>> source)
    {
        try
        {
            return [.. source()];
        }
        catch (Exception)
        {
            // A plugin whose settings cannot be read is not said to use anything.
            return [];
        }
    }

    private static Account ToAccount(StoredAccount account) =>
        new(account.Id, account.Name) { Kind = account.Kind, Ids = [.. account.Ids], IdLabels = [.. account.IdLabels] };

    // A key file has the IDs its plugin named, at most two; every other kind has the ones it always has.
    private static IReadOnlyList<string> Labels(AccountKind kind, IReadOnlyList<string>? named)
    {
        var usual = AccountKinds.IdLabels(kind);
        var given = (named ?? []).Select(label => label?.Trim() ?? string.Empty).Where(label => label.Length > 0).Take(2).ToList();
        return kind == AccountKind.KeyFile && given.Count > 0 ? given : usual;
    }

    private static List<string> Fitted(IReadOnlyList<string>? ids, int count) =>
        [.. Enumerable.Range(0, count).Select(index => index < (ids?.Count ?? 0) ? ids![index]?.Trim() ?? string.Empty : string.Empty)];

    private StoredAccount? Get(string? id) => id is null ? null : Stored.FirstOrDefault(account => account.Id == id);

    private AccountSettings Load()
    {
        var loaded = _store.Load<AccountSettings>(SettingsId);

        // The settings file may have been edited by hand: what has no id or no name is no account, and an id counts once.
        loaded.Accounts = [.. (loaded.Accounts ?? [])
            .Where(account => account is not null && !string.IsNullOrWhiteSpace(account.Id) && !string.IsNullOrWhiteSpace(account.Name))
            .DistinctBy(account => account.Id)];
        foreach (var account in loaded.Accounts)
        {
            var labels = Labels(account.Kind, account.IdLabels);
            account.IdLabels = [.. labels];
            account.Ids = Fitted(account.Ids, labels.Count);
        }

        return loaded;
    }

    private AccountProblem? CheckName(string? name, string? exceptId)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return new AccountProblem(AccountField.Name, "Give the account a name.");
        }

        if (trimmed.Length > MaxNameLength)
        {
            return new AccountProblem(AccountField.Name, $"A name has at most {MaxNameLength} characters.");
        }

        return Stored.Any(account => account.Id != exceptId && string.Equals(account.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            ? new AccountProblem(AccountField.Name, "Another account has this name already.")
            : null;
    }

    private static AccountProblem? CheckIds(StoredAccount account) => CheckEachId(account).FirstOrDefault();

    private static IEnumerable<AccountProblem> CheckEachId(StoredAccount account)
    {
        for (var index = 0; index < account.Ids.Count; index++)
        {
            var field = index == 0 ? AccountField.FirstId : AccountField.SecondId;
            var id = account.Ids[index];
            var label = account.IdLabels[index];

            // The IDs of a key file may be left out here: whoever asks for the account knows which it needs.
            if (id.Length == 0 && account.Kind != AccountKind.KeyFile)
            {
                yield return new AccountProblem(field, account.Kind == AccountKind.UsernameAndPassword ? "Enter the user name." : "Enter the ID.");
            }
            else if (id.Length > MaxIdLength || id.Any(char.IsControl))
            {
                yield return new AccountProblem(field, $"{label} is one line of at most {MaxIdLength} characters.");
            }
        }
    }

    private static string What(AccountKind kind) => kind switch
    {
        AccountKind.UsernameAndPassword => "password",
        AccountKind.IdAndSecret => "secret",
        AccountKind.KeyFile => "key file",
        _ => "token",
    };

    // The secret as it is kept, and what stands against keeping it.
    private static (string Kept, AccountProblem? Problem) CheckSecret(AccountKind kind, string? secret)
    {
        var kept = kind == AccountKind.UsernameAndPassword ? secret ?? string.Empty : secret?.Trim() ?? string.Empty;
        var what = What(kind);
        var wrong = kind switch
        {
            _ when kept.Length == 0 => kind switch
            {
                AccountKind.Token => "Enter the access token.",
                AccountKind.KeyFile => "Choose the key file.",
                _ => $"Enter the {what}.",
            },
            AccountKind.Token when !IsToken(kept) => "This is no access token: it holds a blank or a character a token cannot have.",
            AccountKind.IdAndSecret when !IsToken(kept) => "This is no secret that can be sent: it holds a blank or a character a secret cannot have.",
            AccountKind.UsernameAndPassword when kept.Length > 1024 || kept.Any(char.IsControl) => "A password is one line of at most 1024 characters.",
            AccountKind.KeyFile when kept.Length > MaxKeyFileLength => string.Create(
                CultureInfo.InvariantCulture,
                $"This file is too large to keep in the keyring of your system: it has {kept.Length} characters, and {MaxKeyFileLength} fit."),
            AccountKind.KeyFile when kept.Any(character => character is not ('\r' or '\n' or '\t') && (character < ' ' || character > '~')) =>
                "This is no key file: it holds something that is no text.",
            _ => null,
        };
        return (kept, wrong is null ? null : new AccountProblem(AccountField.Secret, wrong));
    }

    private AccountProblem? Keep(StoredAccount account, string? secret)
    {
        var (kept, problem) = CheckSecret(account.Kind, secret);
        if (problem is not null)
        {
            return problem;
        }

        try
        {
            _secrets.Write(account.SecretKey, kept);
            return null;
        }
        catch (Exception exception)
        {
            return new AccountProblem(AccountField.Secret, $"The keyring of your system did not take the {What(account.Kind)}: {exception.Message}");
        }
    }

    private void Persist()
    {
        _store.Save(SettingsId, _current ?? new AccountSettings());
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

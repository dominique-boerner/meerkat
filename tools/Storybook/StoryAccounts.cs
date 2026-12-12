using Meerkat.Abstractions.Accounts;

namespace Meerkat.Storybook;

/// <summary>
/// The accounts of the storybook, which stand in for those of the app: a story of
/// <see cref="AccountInput"/> finds them under <see cref="Key"/>. They are made up, and what is
/// entered into the form for a new account gets a name here and nothing else: no secret is kept.
/// </summary>
internal sealed class StoryAccounts : IMeerkatAccounts
{
    /// <summary>The key a story names to get these accounts: <c>Accounts="{DynamicResource Story.Accounts}"</c>.</summary>
    public const string Key = "Story.Accounts";

    private readonly List<Account> _accounts =
    [
        new("gitlab", "GitLab Acme, read only"),
        new("github", "GitHub"),
        new("registry", "Registry of images") { Kind = AccountKind.UsernameAndPassword, Ids = ["deploy"], IdLabels = ["Username"] },
    ];

    public event EventHandler? Changed;

    public IReadOnlyList<Account> All() => [.. _accounts];

    /// <summary>Nothing: there is no secret to read.</summary>
    public AccountCredentials? Read(string? accountId) => null;

    /// <summary>True for every account there is, so that the field does not say a secret went missing.</summary>
    public bool HasSecret(string? accountId) => _accounts.Any(account => account.Id == accountId);

    public AccountAddResult Add(AccountDraft draft)
    {
        var name = draft.Name.Trim();
        if (name.Length == 0)
        {
            return AccountAddResult.Failed("Give the account a name.");
        }

        if (_accounts.Any(account => string.Equals(account.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return AccountAddResult.Failed($"There is an account called {name} already.");
        }

        var labels = draft.IdLabels.Count > 0 ? draft.IdLabels : AccountKinds.IdLabels(draft.Kind);
        var account = new Account(Guid.NewGuid().ToString("N"), name) { Kind = draft.Kind, Ids = draft.Ids, IdLabels = labels };
        _accounts.Add(account);
        Changed?.Invoke(this, EventArgs.Empty);
        return AccountAddResult.Added(account);
    }
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions.Accounts;
using Meerkat.App.Accounts;

namespace Meerkat.App.SettingsUi;

/// <summary>What the row of an account is busy with; one thing at a time.</summary>
public enum AccountEdit
{
    None,
    Renaming,
    Renewing,
    Removing,
}

/// <summary>A field for something of an account that is no secret: a user name, an ID.</summary>
public sealed partial class AccountIdField(string label, string value = "") : ObservableObject
{
    [ObservableProperty]
    private string _value = value;

    /// <summary>What is wrong with what was typed; null while nothing is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public string Label { get; } = label;

    public bool HasError => Error is not null;

    // What is said about a field holds for what stood in it.
    partial void OnValueChanged(string value) => Error = null;
}

/// <summary>A kind of account as the page offers it: what it is called, and what it is for.</summary>
public sealed partial class AccountKindChoice(AccountKind kind, string examples, Action<AccountKindChoice> choose) : ObservableObject
{
    [ObservableProperty]
    private bool _isChosen;

    public AccountKind Kind { get; } = kind;

    public string Title { get; } = AccountKinds.Title(kind);

    /// <summary>Where such an account is used, to help with the choice. They are examples, not kinds of their own.</summary>
    public string Examples { get; } = examples;

    [RelayCommand]
    private void Choose() => choose(this);
}

/// <summary>An account as a row of the page: its name, what it holds, and what can be done with it.</summary>
public sealed partial class AccountViewModel : ObservableObject
{
    private readonly AccountRegistry _registry;
    private string? _newKeyFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemovalQuestion))]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMissing), nameof(CanRenew))]
    private bool _hasSecret;

    /// <summary>What the row says below the name: the kind, what is no secret, that the secret is stored, and who uses the account.</summary>
    [ObservableProperty]
    private string _detail = string.Empty;

    /// <summary>What it means that the secret is gone, for the row of an account that lacks it.</summary>
    [ObservableProperty]
    private string _missingText = string.Empty;

    /// <summary>What removing the account means, for the question that is asked first.</summary>
    [ObservableProperty]
    private string _removalConsequence = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRenaming), nameof(IsRenewing), nameof(IsRemoving), nameof(IsIdle))]
    private AccountEdit _edit;

    /// <summary>The name as it is typed while the account is renamed.</summary>
    [ObservableProperty]
    private string _newName = string.Empty;

    /// <summary>The secret as it is typed while it is renewed. It is never read back into the page.</summary>
    [ObservableProperty]
    private string _newSecret = string.Empty;

    /// <summary>The name of the key file that was chosen to take the place of the one that is stored.</summary>
    [ObservableProperty]
    private string _newKeyFileName = NoFile;

    /// <summary>What is wrong with the name; null while nothing is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNameError))]
    private string? _nameError;

    /// <summary>What is wrong with the secret; null while nothing is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSecretError))]
    private string? _secretError;

    public AccountViewModel(AccountRegistry registry, Account account)
    {
        _registry = registry;
        Id = account.Id;
        Kind = account.Kind;
        _name = account.Name;
        Follow(account);
    }

    internal const string NoFile = "No file chosen";

    public string Id { get; }

    public AccountKind Kind { get; }

    public bool IsKeyFile => Kind == AccountKind.KeyFile;

    /// <summary>What is no secret, for changing it while the account is renewed.</summary>
    public ObservableCollection<AccountIdField> Ids { get; } = [];

    public bool HasIds => Ids.Count > 0;

    /// <summary>What the field for the new secret is called: "New token", "New password".</summary>
    public string NewSecretLabel => $"New {AccountKinds.SecretLabel(Kind).ToLowerInvariant()}";

    public bool IsMissing => !HasSecret;

    /// <summary>An account whose secret is gone is not renewed but entered again, which its row says where it says that.</summary>
    public bool CanRenew => HasSecret;

    public bool IsIdle => Edit == AccountEdit.None;

    public bool IsRenaming => Edit == AccountEdit.Renaming;

    public bool IsRenewing => Edit == AccountEdit.Renewing;

    public bool IsRemoving => Edit == AccountEdit.Removing;

    public bool HasNameError => NameError is not null;

    public bool HasSecretError => SecretError is not null;

    public string RemovalQuestion => $"Remove “{Name}”?";

    /// <summary>Takes over what the registry says about the account now.</summary>
    public void Follow(Account account)
    {
        Name = account.Name;
        HasSecret = _registry.HasSecret(Id);
        var users = _registry.UsedBy(Id);
        var listed = users.Count switch
        {
            0 => null,
            1 => users[0],
            _ => $"{string.Join(", ", users.SkipLast(1))} and {users[^1]}",
        };

        var parts = new List<string> { AccountKinds.Title(Kind) };
        for (var index = 0; index < account.Ids.Count; index++)
        {
            if (account.Ids[index].Length > 0)
            {
                parts.Add(Kind == AccountKind.UsernameAndPassword ? account.Ids[index] : $"{Short(account.IdLabels[index])} {Shortened(account.Ids[index])}");
            }
        }

        if (HasSecret)
        {
            parts.Add(Kind switch
            {
                AccountKind.UsernameAndPassword => "password stored",
                AccountKind.IdAndSecret => "secret stored",
                AccountKind.KeyFile => "file stored",
                _ => "stored",
            });
        }

        if (users.Count > 0)
        {
            parts.Add($"used by {string.Join(", ", users)}");
        }

        Detail = string.Join(" · ", parts);
        MissingText = listed is null
            ? "The secret is no longer in your system's keyring. Nothing can sign in with this account."
            : $"The secret is no longer in your system's keyring. {listed} can't sign in.";
        RemovalConsequence = users.Count switch
        {
            0 => "Nothing is known to use it. Its secret is deleted from your system's keyring.",
            1 => $"{listed} uses it and will lose access until you choose another account.",
            _ => $"{listed} use it and will lose access until you choose another account.",
        };

        if (Edit != AccountEdit.Renewing)
        {
            Ids.Clear();
            for (var index = 0; index < account.Ids.Count; index++)
            {
                Ids.Add(new AccountIdField(account.IdLabels[index], account.Ids[index]));
            }
        }
    }

    /// <summary>Takes the key file that was chosen to take the place of the one that is stored.</summary>
    public void SetKeyFile(string fileName, string content)
    {
        _newKeyFile = content;
        NewKeyFileName = fileName;
        SecretError = null;
    }

    // "Issuer ID" reads as "Issuer" in a row, where the ID itself follows.
    private static string Short(string label) =>
        label.EndsWith(" ID", StringComparison.Ordinal) && label.Length > 3 ? label[..^3] : label;

    // An ID is there to be recognised, not to be read out.
    private static string Shortened(string id) => id.Length > 14 ? $"{id[..8]}…" : id;

    // What is said about a field holds for what stood in it: typed over, it is not said any more.
    partial void OnNewNameChanged(string value) => NameError = null;

    partial void OnNewSecretChanged(string value) => SecretError = null;

    [RelayCommand]
    private void Rename()
    {
        NewName = Name;
        Begin(AccountEdit.Renaming);
    }

    [RelayCommand]
    private void Renew() => Begin(AccountEdit.Renewing);

    /// <summary>Opens the row for its secret to be entered again, as "Enter again …" in the row does.</summary>
    public void EnterAgain() => Begin(AccountEdit.Renewing);

    [RelayCommand]
    private void Remove() => Begin(AccountEdit.Removing);

    [RelayCommand]
    private void Cancel()
    {
        Begin(AccountEdit.None);
        if (_registry.Find(Id) is { } account)
        {
            // What was typed over what is no secret is not kept either.
            Follow(account);
        }
    }

    [RelayCommand]
    private void ConfirmRename()
    {
        NameError = _registry.Rename(Id, NewName);
        if (NameError is null)
        {
            Begin(AccountEdit.None);
        }
    }

    [RelayCommand]
    private void ConfirmRenew()
    {
        var problem = _registry.Renew(Id, (IsKeyFile ? _newKeyFile : NewSecret) ?? string.Empty, [.. Ids.Select(id => id.Value)]);
        SecretError = problem is { Field: AccountField.Secret } ? problem.Message : null;
        for (var index = 0; index < Ids.Count; index++)
        {
            Ids[index].Error = problem is not null && problem.Field == (index == 0 ? AccountField.FirstId : AccountField.SecondId) ? problem.Message : null;
        }

        if (problem is null)
        {
            Begin(AccountEdit.None);
        }
    }

    [RelayCommand]
    private void ConfirmRemoval() => _registry.Remove(Id);

    private void Begin(AccountEdit edit)
    {
        Edit = edit;
        NewSecret = string.Empty;
        _newKeyFile = null;
        NewKeyFileName = NoFile;
        NameError = null;
        SecretError = null;
    }
}

/// <summary>The page Accounts: where sign-in details are entered once, for everything that needs them.</summary>
public sealed partial class AccountsPageViewModel : ObservableObject
{
    private readonly AccountRegistry _registry;
    private string? _newKeyFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsEmpty), nameof(ShowsAdd))]
    private bool _hasAccounts;

    /// <summary>True while the page asks which kind of account is added.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdding), nameof(ShowsEmpty), nameof(ShowsAdd))]
    private bool _isChoosingKind;

    /// <summary>True while the fields of the new account are there.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdding), nameof(ShowsEmpty), nameof(ShowsAdd))]
    private bool _isEntering;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewTitle), nameof(NewSecretLabel), nameof(IsKeyFile))]
    private AccountKind _newKind;

    [ObservableProperty]
    private string _newName = string.Empty;

    /// <summary>The secret of the account that is added. It leaves the page when the account is added or the form is closed.</summary>
    [ObservableProperty]
    private string _newSecret = string.Empty;

    [ObservableProperty]
    private string _newKeyFileName = AccountViewModel.NoFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNameError))]
    private string? _nameError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSecretError))]
    private string? _secretError;

    public AccountsPageViewModel(AccountRegistry registry)
    {
        _registry = registry;
        Kinds =
        [
            new AccountKindChoice(AccountKind.Token, "GitHub, GitLab, plugin lists", Choose),
            new AccountKindChoice(AccountKind.UsernameAndPassword, "Docker registries", Choose),
            new AccountKindChoice(AccountKind.IdAndSecret, "Cloudflare Access", Choose),
            new AccountKindChoice(AccountKind.KeyFile, "App Store Connect (.p8)", Choose),
        ];

        // The accounts live as long as Meerkat, the page as long as the settings are open.
        var page = new WeakReference<AccountsPageViewModel>(this);
        EventHandler? follow = null;
        follow = (_, _) =>
        {
            if (page.TryGetTarget(out var target))
            {
                target.Fill();
            }
            else
            {
                registry.Changed -= follow;
                registry.UsesChanged -= follow;
            }
        };
        registry.Changed += follow;
        registry.UsesChanged += follow;
        Fill();
    }

    public ObservableCollection<AccountViewModel> Accounts { get; } = [];

    /// <summary>The kinds of accounts, for choosing one before its fields are shown.</summary>
    public IReadOnlyList<AccountKindChoice> Kinds { get; }

    /// <summary>What is no secret of the account that is added: none for a token, a user name, an ID, or the IDs of a key file.</summary>
    public ObservableCollection<AccountIdField> NewIds { get; } = [];

    public bool IsAdding => IsChoosingKind || IsEntering;

    /// <summary>With no account yet, the page says what goes here and offers to add one in its middle.</summary>
    public bool ShowsEmpty => !HasAccounts && !IsAdding;

    /// <summary>With accounts, the button that adds one is at the top of the card.</summary>
    public bool ShowsAdd => HasAccounts && !IsAdding;

    public string NewTitle => $"New account · {AccountKinds.Title(NewKind)}";

    public string NewSecretLabel => AccountKinds.SecretLabel(NewKind);

    public bool IsKeyFile => NewKind == AccountKind.KeyFile;

    public bool HasNameError => NameError is not null;

    public bool HasSecretError => SecretError is not null;

    /// <summary>What the page promises about a secret, and what it does not.</summary>
    public string Info =>
        "Secrets stay in your system's keyring, never in settings.json. Choosing an account for a plugin gives that plugin its data.";

    /// <summary>Takes the key file that was chosen for the account that is added.</summary>
    public void SetKeyFile(string fileName, string content)
    {
        _newKeyFile = content;
        NewKeyFileName = fileName;
        SecretError = null;
    }

    partial void OnNewNameChanged(string value) => NameError = null;

    partial void OnNewSecretChanged(string value) => SecretError = null;

    [RelayCommand]
    private void Add()
    {
        Forget();
        Choose(Kinds[0]);
        IsEntering = false;
        IsChoosingKind = true;
    }

    /// <summary>From the choice of the kind to its fields.</summary>
    [RelayCommand]
    private void Next()
    {
        NewKind = Kinds.First(kind => kind.IsChosen).Kind;
        NewIds.Clear();
        foreach (var label in AccountKinds.IdLabels(NewKind))
        {
            NewIds.Add(new AccountIdField(IsKeyFile ? $"{label} (optional)" : label));
        }

        IsChoosingKind = false;
        IsEntering = true;
    }

    /// <summary>Back from the fields to the choice of the kind. What was typed is gone: it may not fit the other kind.</summary>
    [RelayCommand]
    private void BackToKind()
    {
        Forget();
        IsEntering = false;
        IsChoosingKind = true;
    }

    [RelayCommand]
    private void CancelAdd()
    {
        IsChoosingKind = false;
        IsEntering = false;
        Forget();
    }

    [RelayCommand]
    private void ConfirmAdd()
    {
        var draft = new AccountDraft
        {
            Name = NewName,
            Kind = NewKind,
            Secret = (IsKeyFile ? _newKeyFile : NewSecret) ?? string.Empty,
            Ids = [.. NewIds.Select(id => id.Value)],
        };

        // Everything that is wrong is said at once, each below its field.
        var problems = _registry.Check(draft);
        if (problems.Count == 0 && _registry.TryAdd(draft, out var refused) is null && refused is not null)
        {
            problems = [refused];
        }

        NameError = problems.FirstOrDefault(problem => problem.Field == AccountField.Name)?.Message;
        SecretError = problems.FirstOrDefault(problem => problem.Field == AccountField.Secret)?.Message;
        for (var index = 0; index < NewIds.Count; index++)
        {
            var field = index == 0 ? AccountField.FirstId : AccountField.SecondId;
            NewIds[index].Error = problems.FirstOrDefault(problem => problem.Field == field)?.Message;
        }

        if (problems.Count == 0)
        {
            CancelAdd();
        }
    }

    private void Choose(AccountKindChoice chosen)
    {
        foreach (var kind in Kinds)
        {
            kind.IsChosen = ReferenceEquals(kind, chosen);
        }
    }

    private void Forget()
    {
        NewName = string.Empty;
        NewSecret = string.Empty;
        _newKeyFile = null;
        NewKeyFileName = AccountViewModel.NoFile;
        NameError = null;
        SecretError = null;
        foreach (var id in NewIds)
        {
            id.Value = string.Empty;
        }
    }

    /// <summary>Reads anew what the rows say, such as who uses an account.</summary>
    public void Refresh() => Fill();

    /// <summary>The rows follow the accounts: a row stays while its account does, so that what is typed in it is not lost.</summary>
    private void Fill()
    {
        var accounts = _registry.All();
        foreach (var gone in Accounts.Where(row => accounts.All(account => account.Id != row.Id)).ToList())
        {
            Accounts.Remove(gone);
        }

        for (var index = 0; index < accounts.Count; index++)
        {
            var account = accounts[index];
            if (Accounts.FirstOrDefault(row => row.Id == account.Id) is { } row)
            {
                row.Follow(account);
                var at = Accounts.IndexOf(row);
                if (at != index)
                {
                    Accounts.Move(at, index);
                }
            }
            else
            {
                Accounts.Insert(index, new AccountViewModel(_registry, account));
            }
        }

        HasAccounts = Accounts.Count > 0;
    }
}

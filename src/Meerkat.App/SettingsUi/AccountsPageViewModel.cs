using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Accounts;

namespace Meerkat.App.SettingsUi;

/// <summary>What the row of an account is busy with; one thing at a time.</summary>
public enum AccountEdit
{
    None,
    Renaming,
    RenewingToken,
    Removing,
}

/// <summary>An account as a row of the page: its name, and what can be done with it.</summary>
public sealed partial class AccountViewModel : ObservableObject
{
    private readonly AccountRegistry _registry;

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(State), nameof(LacksToken))]
    private bool _hasToken;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRenaming), nameof(IsRenewingToken), nameof(IsRemoving), nameof(IsIdle))]
    private AccountEdit _edit;

    /// <summary>The name as it is typed while the account is renamed.</summary>
    [ObservableProperty]
    private string _newName = string.Empty;

    /// <summary>The token as it is typed while it is renewed. It is never read back into the page.</summary>
    [ObservableProperty]
    private string _newToken = string.Empty;

    /// <summary>What is wrong with what was typed; null while nothing is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public AccountViewModel(AccountRegistry registry, string id, string name)
    {
        _registry = registry;
        Id = id;
        _name = name;
        _hasToken = registry.HasToken(id);
    }

    public string Id { get; }

    /// <summary>What the row says below the name: where the token is, or that there is none.</summary>
    public string State => HasToken
        ? "Token kept in the keyring of your system"
        : "The keyring of your system holds no token for this account. Renew it.";

    public bool LacksToken => !HasToken;

    public bool IsIdle => Edit == AccountEdit.None;

    public bool IsRenaming => Edit == AccountEdit.Renaming;

    public bool IsRenewingToken => Edit == AccountEdit.RenewingToken;

    public bool IsRemoving => Edit == AccountEdit.Removing;

    public bool HasError => Error is not null;

    public string RemovalQuestion => $"Remove {Name}? Its token is deleted, and whatever uses the account loses access.";

    /// <summary>Reads again what the registry says of the account, after something else changed it.</summary>
    internal void Refresh(string name)
    {
        Name = name;
        HasToken = _registry.HasToken(Id);
        OnPropertyChanged(nameof(RemovalQuestion));
    }

    [RelayCommand]
    private void Rename()
    {
        NewName = Name;
        Begin(AccountEdit.Renaming);
    }

    [RelayCommand]
    private void RenewToken() => Begin(AccountEdit.RenewingToken);

    [RelayCommand]
    private void Remove() => Begin(AccountEdit.Removing);

    [RelayCommand]
    private void Cancel() => Begin(AccountEdit.None);

    [RelayCommand]
    private void ConfirmRename()
    {
        Error = _registry.Rename(Id, NewName);
        if (Error is null)
        {
            Begin(AccountEdit.None);
        }
    }

    [RelayCommand]
    private void ConfirmToken()
    {
        Error = _registry.RenewToken(Id, NewToken);
        if (Error is null)
        {
            Begin(AccountEdit.None);
        }
    }

    [RelayCommand]
    private void ConfirmRemoval() => _registry.Remove(Id);

    // What was said about the last attempt is not said about the next.
    partial void OnNewNameChanged(string value) => Error = null;

    partial void OnNewTokenChanged(string value) => Error = null;

    private void Begin(AccountEdit edit)
    {
        // Whatever was typed for the last thing is not kept for the next, a token least of all.
        NewToken = string.Empty;
        Error = null;
        Edit = edit;
    }
}

/// <summary>
/// The page on which access tokens are entered, once for everything that needs one: a name and the
/// token. Which account a widget or a plugin uses is chosen on the page of that widget.
/// </summary>
public sealed partial class AccountsPageViewModel : ObservableObject
{
    private readonly AccountRegistry _registry;

    [ObservableProperty]
    private bool _isAdding;

    [ObservableProperty]
    private string _newName = string.Empty;

    [ObservableProperty]
    private string _newToken = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public AccountsPageViewModel(AccountRegistry registry)
    {
        _registry = registry;
        Fill();

        // The registry lives as long as Meerkat, this page as long as the settings window: the registry must not keep it alive.
        FollowRegistry(registry, new WeakReference<AccountsPageViewModel>(this));
    }

    public ObservableCollection<AccountViewModel> Accounts { get; } = [];

    public bool HasAccounts => Accounts.Count > 0;

    public bool HasError => Error is not null;

    /// <summary>What the page promises about a token, and what it does not.</summary>
    public string Info =>
        "A token is kept in the keyring of your system, never in the settings file. Whatever you choose an account for gets its token, "
        + "a plugin as well: choose one only for a plugin you trust with it.";

    [RelayCommand]
    private void Add()
    {
        NewName = string.Empty;
        NewToken = string.Empty;
        Error = null;
        IsAdding = true;
    }

    [RelayCommand]
    private void CancelAdd()
    {
        NewToken = string.Empty;
        Error = null;
        IsAdding = false;
    }

    [RelayCommand]
    private void ConfirmAdd()
    {
        var result = _registry.Add(NewName, NewToken);
        Error = result.Error;
        if (result.Succeeded)
        {
            NewName = string.Empty;
            NewToken = string.Empty;
            IsAdding = false;
        }
    }

    // What was said about the last attempt is not said about the next.
    partial void OnNewNameChanged(string value) => Error = null;

    partial void OnNewTokenChanged(string value) => Error = null;

    private static void FollowRegistry(AccountRegistry registry, WeakReference<AccountsPageViewModel> page)
    {
        registry.Changed += OnChanged;

        void OnChanged(object? sender, EventArgs e)
        {
            if (page.TryGetTarget(out var alive))
            {
                alive.Fill();
            }
            else
            {
                registry.Changed -= OnChanged;
            }
        }
    }

    /// <summary>Lists the accounts as the registry has them, and keeps the rows that are still theirs, with what is typed in them.</summary>
    private void Fill()
    {
        var current = _registry.All();
        foreach (var gone in Accounts.Where(row => current.All(account => account.Id != row.Id)).ToList())
        {
            Accounts.Remove(gone);
        }

        for (var index = 0; index < current.Count; index++)
        {
            var account = current[index];
            if (Accounts.FirstOrDefault(row => row.Id == account.Id) is { } known)
            {
                known.Refresh(account.Name);
                var at = Accounts.IndexOf(known);
                if (at != index)
                {
                    Accounts.Move(at, index);
                }
            }
            else
            {
                Accounts.Insert(index, new AccountViewModel(_registry, account.Id, account.Name));
            }
        }

        OnPropertyChanged(nameof(HasAccounts));
    }
}

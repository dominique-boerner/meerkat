using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Meerkat.Abstractions.Accounts;

/// <summary>
/// The field for an account: it offers the accounts the user entered and "New account …", which adds
/// one on the spot. Show it wherever a widget needs an access token, in place of a field the token is
/// typed into; set <see cref="Accounts"/> to <see cref="IMeerkatApp.Accounts"/> and bind
/// <see cref="AccountId"/> to what the widget stores. When the account that was chosen is removed, the
/// field is empty again and <see cref="AccountId"/> is null.
/// </summary>
public sealed class AccountInput : UserControl
{
    public static readonly StyledProperty<IMeerkatAccounts?> AccountsProperty =
        AvaloniaProperty.Register<AccountInput, IMeerkatAccounts?>(nameof(Accounts));

    public static readonly StyledProperty<string?> AccountIdProperty =
        AvaloniaProperty.Register<AccountInput, string?>(nameof(AccountId), defaultBindingMode: BindingMode.TwoWay);

    private static readonly Entry NewAccount = new(null, "New account …");

    private readonly ComboBox _choice = new()
    {
        Name = "Choice",
        HorizontalAlignment = HorizontalAlignment.Stretch,
        PlaceholderText = "Choose an account",
        DisplayMemberBinding = new Binding(nameof(Entry.Title)),
    };

    private readonly TextBox _name = new() { Name = "NameBox", PlaceholderText = "Name, such as GitLab Acme, read only" };
    private readonly TextBox _token = new() { Name = "TokenBox", PlaceholderText = "Access token", PasswordChar = '●', Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _error = new() { Name = "Error", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), IsVisible = false };
    private readonly Button _add = new() { Name = "AddButton", Content = "Add account", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button _cancel = new() { Name = "CancelButton", Content = "Cancel" };
    private readonly StackPanel _form = new() { Name = "NewAccountForm", Margin = new Thickness(0, 8, 0, 0), IsVisible = false };

    private IMeerkatAccounts? _followed;
    private bool _isFilling;
    private bool _isAttached;

    public AccountInput()
    {
        var hint = new TextBlock
        {
            Text = "The token is kept in the keyring of your system, and is found on the page Accounts from then on.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        };
        hint.Bind(ThemeProperty, hint.GetResourceObservable("Overlay.Hint"));
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("Overlay.Danger"));
        _add.Bind(ThemeProperty, _add.GetResourceObservable("Overlay.PrimaryButton"));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(_cancel);
        buttons.Children.Add(_add);
        _form.Children.Add(_name);
        _form.Children.Add(_token);
        _form.Children.Add(hint);
        _form.Children.Add(_error);
        _form.Children.Add(buttons);

        var layout = new StackPanel();
        layout.Children.Add(_choice);
        layout.Children.Add(_form);
        Content = layout;

        _choice.SelectionChanged += (_, _) => OnChosen();
        _add.Click += (_, _) => AddAccount();
        _cancel.Click += (_, _) => CloseForm();
        _token.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                AddAccount();
            }
        };
    }

    /// <summary>Where the accounts come from: <see cref="IMeerkatApp.Accounts"/>. Without it the field offers nothing.</summary>
    public IMeerkatAccounts? Accounts
    {
        get => GetValue(AccountsProperty);
        set => SetValue(AccountsProperty, value);
    }

    /// <summary>The <see cref="Account.Id"/> of the account that is chosen; null while none is.</summary>
    public string? AccountId
    {
        get => GetValue(AccountIdProperty);
        set => SetValue(AccountIdProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        Follow(Accounts);
        Fill();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;

        // The accounts live as long as Meerkat, the field as long as the page it stands on.
        Follow(null);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AccountsProperty)
        {
            if (_isAttached)
            {
                Follow(Accounts);
            }

            Fill();
        }
        else if (change.Property == AccountIdProperty)
        {
            Select();
        }
    }

    private void Follow(IMeerkatAccounts? accounts)
    {
        if (ReferenceEquals(_followed, accounts))
        {
            return;
        }

        if (_followed is not null)
        {
            _followed.Changed -= OnAccountsChanged;
        }

        _followed = accounts;
        if (accounts is not null)
        {
            accounts.Changed += OnAccountsChanged;
        }
    }

    private void OnAccountsChanged(object? sender, EventArgs e) => Fill();

    /// <summary>Lists the accounts anew, and lets go of an account that is no longer among them.</summary>
    private void Fill()
    {
        if (Accounts is not { } accounts)
        {
            _choice.ItemsSource = null;
            return;
        }

        var all = accounts.All();
        _isFilling = true;
        try
        {
            _choice.ItemsSource = (Entry[])[.. all.Select(account => new Entry(account.Id, account.Name)), NewAccount];
        }
        finally
        {
            _isFilling = false;
        }

        if (AccountId is { } chosen && all.All(account => account.Id != chosen))
        {
            // The account was removed: whoever stored it learns that there is none any more.
            SetCurrentValue(AccountIdProperty, null);
        }

        Select();
    }

    /// <summary>Shows the account that is chosen, or nothing while the form for a new one is open.</summary>
    private void Select()
    {
        _isFilling = true;
        try
        {
            _choice.SelectedItem = _form.IsVisible
                ? NewAccount
                : (_choice.ItemsSource as Entry[])?.FirstOrDefault(entry => entry.Id is not null && entry.Id == AccountId);
        }
        finally
        {
            _isFilling = false;
        }
    }

    private void OnChosen()
    {
        if (_isFilling || _choice.SelectedItem is not Entry entry)
        {
            return;
        }

        if (entry.Id is null)
        {
            _form.IsVisible = true;
            _name.Focus();
            return;
        }

        _form.IsVisible = false;
        Forget();
        SetCurrentValue(AccountIdProperty, entry.Id);
    }

    private void AddAccount()
    {
        if (Accounts is not { } accounts)
        {
            return;
        }

        var result = accounts.Add(_name.Text ?? string.Empty, _token.Text ?? string.Empty);
        if (result.Account is not { } added)
        {
            _error.Text = result.Error;
            _error.IsVisible = true;
            return;
        }

        _form.IsVisible = false;
        Forget();
        SetCurrentValue(AccountIdProperty, added.Id);
        Select();
    }

    private void CloseForm()
    {
        _form.IsVisible = false;
        Forget();
        Select();
    }

    /// <summary>What was typed is not kept in the field once the form closed, the token least of all.</summary>
    private void Forget()
    {
        _name.Text = string.Empty;
        _token.Text = string.Empty;
        _error.Text = null;
        _error.IsVisible = false;
    }

    /// <summary>A line of the list: an account, or with no id the line that adds one.</summary>
    private sealed record Entry(string? Id, string Title);
}

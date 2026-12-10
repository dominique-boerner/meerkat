using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Meerkat.Abstractions.Accounts;

/// <summary>
/// The field for an account: it offers the accounts of one <see cref="Kind"/> that the user entered
/// and "New account …", which adds one on the spot. Show it wherever a widget signs in somewhere, in
/// place of fields the sign-in details are typed into; set <see cref="Accounts"/> to
/// <see cref="IMeerkatApp.Accounts"/> and bind <see cref="AccountId"/> to what the widget stores. When
/// the account that was chosen is removed, the field is empty again, says so, and
/// <see cref="AccountId"/> is null.
/// </summary>
public sealed class AccountInput : UserControl
{
    public static readonly StyledProperty<IMeerkatAccounts?> AccountsProperty =
        AvaloniaProperty.Register<AccountInput, IMeerkatAccounts?>(nameof(Accounts));

    public static readonly StyledProperty<string?> AccountIdProperty =
        AvaloniaProperty.Register<AccountInput, string?>(nameof(AccountId), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<AccountKind> KindProperty =
        AvaloniaProperty.Register<AccountInput, AccountKind>(nameof(Kind));

    public static readonly StyledProperty<IReadOnlyList<string>?> IdLabelsProperty =
        AvaloniaProperty.Register<AccountInput, IReadOnlyList<string>?>(nameof(IdLabels));

    private readonly ComboBox _choice = new()
    {
        Name = "Choice",
        HorizontalAlignment = HorizontalAlignment.Stretch,
        PlaceholderText = "Choose an account …",
    };

    private readonly TextBlock _noneText = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _noneAdd = new() { Name = "NewAccountButton", Content = "+ New account …", Margin = new Thickness(12, 0, 0, 0) };
    private readonly DockPanel _none = new() { Name = "NoAccount", IsVisible = false };
    private readonly TextBlock _removed = Line("Removed", "The account that was used here was removed. Choose another one.");
    private readonly TextBlock _notice = Line("Notice", null);
    private readonly TextBlock _missing = Line("MissingSecret", "The secret of this account is missing from your system's keyring. Enter it again on the page Accounts.");

    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBox _name = new() { Name = "NameBox", PlaceholderText = "Such as GitLab Acme, read only" };
    private readonly StackPanel _ids = new();
    private readonly TextBlock _secretLabel = Label(null);
    private readonly TextBox _secret = new() { Name = "SecretBox", PasswordChar = '●' };
    private readonly TextBlock _fileName = new() { Name = "KeyFileName", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _fileChoose = new() { Name = "ChooseFileButton", Content = "Choose a file …", Margin = new Thickness(12, 0, 0, 0) };
    private readonly DockPanel _file = new() { Name = "KeyFilePanel" };
    private readonly TextBlock _fileHint = Line("KeyFileHint", "Meerkat stores the content. You can delete or move the file afterwards.");
    private readonly TextBlock _error = Line("Error", null);
    private readonly Button _add = new() { Name = "AddButton", Content = "Add and use", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button _cancel = new() { Name = "CancelButton", Content = "Cancel" };
    private readonly StackPanel _form = new() { Name = "NewAccountForm", Margin = new Thickness(0, 8, 0, 0), IsVisible = false };

    private readonly List<TextBox> _idBoxes = [];
    private IMeerkatAccounts? _followed;
    private string? _keyFile;
    private bool _isFilling;
    private bool _isAttached;
    private bool _hasAny;
    private bool _wasRemoved;

    public AccountInput()
    {
        foreach (var hint in (TextBlock[])[_notice, _fileHint])
        {
            hint.Bind(ThemeProperty, hint.GetResourceObservable("Overlay.Hint"));
        }

        _noneText.Bind(TextBlock.ForegroundProperty, _noneText.GetResourceObservable("Overlay.TextMuted"));
        _removed.Bind(TextBlock.ForegroundProperty, _removed.GetResourceObservable("Overlay.Danger"));
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("Overlay.Danger"));
        _missing.Bind(TextBlock.ForegroundProperty, _missing.GetResourceObservable("Overlay.Warning"));
        _add.Bind(ThemeProperty, _add.GetResourceObservable("Overlay.PrimaryButton"));

        _choice.ItemTemplate = new FuncDataTemplate<Entry>((entry, _) => Row(entry), supportsRecycling: false);

        DockPanel.SetDock(_noneAdd, Dock.Right);
        _none.Children.Add(_noneAdd);
        _none.Children.Add(_noneText);

        DockPanel.SetDock(_fileChoose, Dock.Right);
        _file.Children.Add(_fileChoose);
        _file.Children.Add(_fileName);

        var also = Line("Also", "The account also appears under Accounts.");
        also.Bind(ThemeProperty, also.GetResourceObservable("Overlay.Hint"));
        also.IsVisible = true;
        _fileHint.IsVisible = true;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(_cancel);
        buttons.Children.Add(_add);
        _form.Children.Add(_title);
        _form.Children.Add(Label("Name"));
        _form.Children.Add(_name);
        _form.Children.Add(_ids);
        _form.Children.Add(_secretLabel);
        _form.Children.Add(_secret);
        _form.Children.Add(_file);
        _form.Children.Add(_fileHint);
        _form.Children.Add(_error);
        _form.Children.Add(buttons);
        _form.Children.Add(also);

        var layout = new StackPanel();
        layout.Children.Add(_choice);
        layout.Children.Add(_none);
        layout.Children.Add(_removed);
        layout.Children.Add(_notice);
        layout.Children.Add(_missing);
        layout.Children.Add(_form);
        Content = layout;

        _choice.SelectionChanged += (_, _) => OnChosen();
        _noneAdd.Click += (_, _) => OpenForm();
        _fileChoose.Click += (_, _) => _ = ChooseFileAsync();
        _add.Click += (_, _) => AddAccount();
        _cancel.Click += (_, _) => CloseForm();
        _secret.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                AddAccount();
            }
        };

        BuildForm();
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

    /// <summary>Which kind of account is needed here. The field offers the accounts of this kind and adds one of it; left out, a token.</summary>
    public AccountKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>
    /// For <see cref="AccountKind.KeyFile"/>: what the IDs that go with the file are called, at most
    /// two, such as "Issuer ID" and "Key ID". An ID that is named here has to be entered. Left out, the
    /// field asks for a first and a second ID, and neither has to be there.
    /// </summary>
    public IReadOnlyList<string>? IdLabels
    {
        get => GetValue(IdLabelsProperty);
        set => SetValue(IdLabelsProperty, value);
    }

    /// <summary>Hands the form for a new account a key file, as choosing one with the dialog of the system does.</summary>
    /// <param name="fileName">The name of the file, which is shown.</param>
    /// <param name="content">What the file holds, which is what the account keeps.</param>
    public void UseKeyFile(string fileName, string content)
    {
        _keyFile = content;
        _fileName.Text = fileName;
        _fileChoose.Content = "Choose another …";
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
        else if (change.Property == KindProperty || change.Property == IdLabelsProperty)
        {
            BuildForm();
            Fill();
        }
        else if (change.Property == AccountIdProperty)
        {
            if (AccountId is not null)
            {
                _wasRemoved = false;
            }

            Select();
        }
    }

    private static TextBlock Line(string name, string? text) =>
        new() { Name = name, Text = text, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), IsVisible = false };

    private static TextBlock Label(string? text)
    {
        var label = new TextBlock { Text = text, Margin = new Thickness(0, 8, 0, 4) };
        label.Bind(ThemeProperty, label.GetResourceObservable("Overlay.FormLabel"));
        return label;
    }

    private static Control Row(Entry? entry)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (entry?.Id is not null)
        {
            row.Children.Add(new AccountKindIcon { Kind = entry.Kind });
        }

        row.Children.Add(new TextBlock { Text = entry?.Title, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    // How the kind reads in the middle of a sentence.
    private static string Words(AccountKind kind) => kind switch
    {
        AccountKind.UsernameAndPassword => "username-and-password",
        AccountKind.IdAndSecret => "ID-and-secret",
        AccountKind.KeyFile => "key file",
        _ => "token",
    };

    private static string Given(AccountKind kind) => kind switch
    {
        AccountKind.UsernameAndPassword => "user name and password",
        AccountKind.IdAndSecret => "ID and secret",
        AccountKind.KeyFile => "key file and IDs",
        _ => "token",
    };

    // A plugin names the IDs of a key file; every other kind has the ones it always has.
    private IReadOnlyList<string> Labels() =>
        Kind == AccountKind.KeyFile && IdLabels is { Count: > 0 } named ? [.. named.Take(2)] : AccountKinds.IdLabels(Kind);

    private bool IdsAreNeeded => Kind != AccountKind.KeyFile || IdLabels is { Count: > 0 };

    /// <summary>The form asks for what the kind has: its IDs, and a secret that is typed or a file that is chosen.</summary>
    private void BuildForm()
    {
        _title.Text = $"New {Words(Kind)} account";
        _noneText.Text = $"No {Words(Kind)} account yet";
        _ids.Children.Clear();
        _idBoxes.Clear();
        var labels = Labels();
        for (var index = 0; index < labels.Count; index++)
        {
            var box = new TextBox { Name = $"IdBox{index + 1}" };
            _idBoxes.Add(box);
            _ids.Children.Add(Label(IdsAreNeeded ? labels[index] : $"{labels[index]} (optional)"));
            _ids.Children.Add(box);
        }

        var isFile = Kind == AccountKind.KeyFile;
        _secretLabel.Text = AccountKinds.SecretLabel(Kind);
        _secret.IsVisible = !isFile;
        _file.IsVisible = isFile;
        _fileHint.IsVisible = isFile;
        Forget();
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
            _hasAny = false;
            Show();
            return;
        }

        var all = accounts.All(Kind);
        _hasAny = all.Count > 0;
        _isFilling = true;
        try
        {
            _choice.ItemsSource = (Entry[])[
                .. all.Select(account => new Entry(account.Id, account.Name, account.Kind)),
                new Entry(null, $"+ New {Words(Kind)} account …", Kind)];
        }
        finally
        {
            _isFilling = false;
        }

        // Only on a page that is shown: before that, the kind may not be set yet, and no account would seem to fit.
        if (_isAttached && AccountId is { } chosen && all.All(account => account.Id != chosen))
        {
            // The account was removed: whoever stored it learns that there is none any more.
            _wasRemoved = true;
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
            var entries = _choice.ItemsSource as Entry[];
            _choice.SelectedItem = _form.IsVisible
                ? entries?.FirstOrDefault(entry => entry.Id is null)
                : entries?.FirstOrDefault(entry => entry.Id is not null && entry.Id == AccountId);
        }
        finally
        {
            _isFilling = false;
        }

        Show();
    }

    /// <summary>What stands around the choice follows from what is chosen.</summary>
    private void Show()
    {
        var isAdding = _form.IsVisible;
        var chosen = isAdding ? null : Accounts?.Find(AccountId);
        _choice.IsVisible = _hasAny || isAdding;
        _none.IsVisible = Accounts is not null && !_hasAny && !isAdding;
        _removed.IsVisible = _wasRemoved && chosen is null && !isAdding;
        _notice.IsVisible = chosen is not null && Accounts?.Recipient is not null;
        _notice.Text = $"{Accounts?.Recipient} gets this account's {Given(Kind)}. Choose one only for a plugin you trust with it.";
        _missing.IsVisible = chosen is not null && Accounts?.HasSecret(chosen.Id) == false;
    }

    private void OnChosen()
    {
        if (_isFilling || _choice.SelectedItem is not Entry entry)
        {
            return;
        }

        if (entry.Id is null)
        {
            OpenForm();
            return;
        }

        _form.IsVisible = false;
        Forget();
        SetCurrentValue(AccountIdProperty, entry.Id);
        Show();
    }

    private void OpenForm()
    {
        _form.IsVisible = true;
        Select();
        _name.Focus();
    }

    private async Task ChooseFileAsync()
    {
        try
        {
            if (await AccountKeyFiles.ChooseAsync(this) is { } file)
            {
                UseKeyFile(file.Name, file.Content);
            }
        }
        catch (IOException exception)
        {
            Fail($"The file could not be read: {exception.Message}");
        }
    }

    private void AddAccount()
    {
        if (Accounts is not { } accounts)
        {
            return;
        }

        var labels = Labels();
        var ids = _idBoxes.Select(box => box.Text?.Trim() ?? string.Empty).ToList();
        if (Kind == AccountKind.KeyFile && IdsAreNeeded && ids.FindIndex(id => id.Length == 0) is >= 0 and var missing)
        {
            Fail($"Enter the {labels[missing]}.");
            return;
        }

        var result = accounts.Add(new AccountDraft
        {
            Name = _name.Text ?? string.Empty,
            Kind = Kind,
            Secret = (Kind == AccountKind.KeyFile ? _keyFile : _secret.Text) ?? string.Empty,
            Ids = ids,
            IdLabels = labels,
        });
        if (result.Account is not { } added)
        {
            Fail(result.Error);
            return;
        }

        _form.IsVisible = false;
        Forget();
        SetCurrentValue(AccountIdProperty, added.Id);
        Select();
    }

    private void Fail(string? error)
    {
        _error.Text = error;
        _error.IsVisible = true;
    }

    private void CloseForm()
    {
        _form.IsVisible = false;
        Forget();
        Select();
    }

    /// <summary>What was typed is not kept in the field once the form closed, the secret least of all.</summary>
    private void Forget()
    {
        _name.Text = string.Empty;
        _secret.Text = string.Empty;
        foreach (var box in _idBoxes)
        {
            box.Text = string.Empty;
        }

        _keyFile = null;
        _fileName.Text = "No file chosen";
        _fileChoose.Content = "Choose a file …";
        _error.Text = null;
        _error.IsVisible = false;
    }

    /// <summary>A line of the list: an account, or with no id the line that adds one.</summary>
    private sealed record Entry(string? Id, string Title, AccountKind Kind);
}

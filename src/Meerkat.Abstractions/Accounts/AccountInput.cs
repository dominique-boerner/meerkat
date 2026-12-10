using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Meerkat.Abstractions.Accounts;

/// <summary>
/// The field for an account: it offers the accounts of one <see cref="Kind"/> that the user entered
/// and a line that adds one on the spot. Show it wherever a widget signs in somewhere, in place of
/// fields the sign-in details are typed into; set <see cref="Accounts"/> to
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

    public static readonly StyledProperty<IReadOnlyList<string>?> OptionalIdLabelsProperty =
        AvaloniaProperty.Register<AccountInput, IReadOnlyList<string>?>(nameof(OptionalIdLabels));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<AccountInput, string?>(nameof(Label), "Account");

    public static readonly StyledProperty<string?> PurposeProperty =
        AvaloniaProperty.Register<AccountInput, string?>(nameof(Purpose));

    private const string LockSign = "M4.5,7.5 H11.5 V13.5 H4.5 Z M6,7.5 V5.5 A2,2 0 0 1 10,5.5 V7.5";
    private const string WarningSign = "M8,2.5 L14,13.5 H2 Z M8,6.5 V10 M8,11.8 V12";
    private const string CheckSign = "M3,8.5 L6.5,12 L13,4.5";

    private readonly ComboBox _choice = new()
    {
        Name = "Choice",
        HorizontalAlignment = HorizontalAlignment.Stretch,
        PlaceholderText = "Choose an account …",
    };

    private readonly TextBlock _label = new() { Name = "Label" };
    private readonly TextBlock _kind = new() { Name = "KindName", FontSize = 11, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly StackPanel _header = new() { Name = "Header", Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock _purpose = Line("Purpose", null);
    private readonly TextBlock _noneText = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _noneAdd = Link("NewAccountButton", "+ New account …");
    private readonly Border _none = new() { Name = "NoAccount", IsVisible = false, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 6) };
    private readonly TextBlock _removed = Line("Removed", "The account that was used here was removed. Choose another one.");
    private readonly TextBlock _notice = new() { Name = "Notice", FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly Border _noticeBox;
    private readonly TextBlock _missing = new() { Name = "MissingSecret", FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly Button _missingLink = Link("EnterAgainButton", "Enter again …");
    private readonly Border _missingBox;

    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBox _name = new() { Name = "NameBox", PlaceholderText = "Such as GitLab Acme, read only" };
    private readonly StackPanel _ids = new();
    private readonly TextBlock _secretLabel = FieldLabel(null);
    private readonly TextBox _secret = new() { Name = "SecretBox", PasswordChar = '●' };
    private readonly TextBlock _fileName = new() { Name = "KeyFileName", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _fileChoose = new() { Name = "ChooseFileButton", Content = "Choose a file …", Margin = new Thickness(12, 0, 0, 0) };
    private readonly DockPanel _file = new() { Name = "KeyFilePanel" };
    private readonly TextBlock _fileHint = Line("KeyFileHint", "Meerkat stores the content. You can delete or move the file afterwards.");
    private readonly TextBlock _error = Line("Error", null);
    private readonly Button _add = new() { Name = "AddButton", Content = "Add and use", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button _cancel = new() { Name = "CancelButton", Content = "Cancel" };
    private readonly StackPanel _form = new() { Name = "NewAccountForm" };
    private readonly Border _formBox = new() { IsVisible = false, Margin = new Thickness(0, 8, 0, 0), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 12) };
    private readonly TextBlock _also = Line("Also", "The account also appears under Accounts.");

    private readonly List<TextBox> _idBoxes = [];
    private IMeerkatAccounts? _followed;
    private readonly Border _choiceFrame = new() { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Margin = new Thickness(-1) };
    private IDisposable? _removedBorder;
    private string? _keyFile;
    private bool _isFilling;
    private bool _isAttached;
    private bool _hasAny;
    private bool _wasRemoved;

    public AccountInput()
    {
        foreach (var hint in (TextBlock[])[_purpose, _fileHint, _also])
        {
            hint.Bind(ThemeProperty, hint.GetResourceObservable("Overlay.Hint"));
        }

        _label.Bind(ThemeProperty, _label.GetResourceObservable("Overlay.FormLabel"));
        Muted(_kind);
        Muted(_noneText);
        Muted(_notice);
        _removed.Bind(TextBlock.ForegroundProperty, _removed.GetResourceObservable("Overlay.Danger"));
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("Overlay.Danger"));
        _missing.Bind(TextBlock.ForegroundProperty, _missing.GetResourceObservable("Overlay.Warning"));
        _add.Bind(ThemeProperty, _add.GetResourceObservable("Overlay.PrimaryButton"));
        _none.Bind(Border.BorderBrushProperty, _none.GetResourceObservable("Overlay.Border"));
        _formBox.Bind(Border.BorderBrushProperty, _formBox.GetResourceObservable("Overlay.Border"));
        _formBox.Bind(Border.BackgroundProperty, _formBox.GetResourceObservable("Overlay.Surface"));

        // In the list the account that is chosen has a tick; the field itself shows it without one.
        _choice.ItemTemplate = new FuncDataTemplate<Entry>((entry, _) => Row(entry, withTick: true), supportsRecycling: false);
        _choice.SelectionBoxItemTemplate = new FuncDataTemplate<Entry>((entry, _) => Row(entry, withTick: false), supportsRecycling: false);

        _header.Children.Add(_label);
        _header.Children.Add(_kind);

        var none = new DockPanel();
        DockPanel.SetDock(_noneAdd, Dock.Right);
        _noneAdd.Margin = new Thickness(12, 0, 0, 0);
        none.Children.Add(_noneAdd);
        none.Children.Add(Sign(null, "Overlay.TextMuted", Kind, out _));
        none.Children.Add(_noneText);
        _none.Child = none;

        _noticeBox = Box("NoticeBox", LockSign, "Overlay.Surface", "Overlay.TextMuted", _notice, link: null);
        _missingBox = Box("MissingSecretBox", WarningSign, "Overlay.WarningSurface", "Overlay.Warning", _missing, _missingLink);

        DockPanel.SetDock(_fileChoose, Dock.Right);
        _file.Children.Add(_fileChoose);
        _file.Children.Add(_fileName);
        _fileHint.IsVisible = true;
        _also.IsVisible = false;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(_cancel);
        buttons.Children.Add(_add);
        _form.Children.Add(_title);
        _form.Children.Add(FieldLabel("Name"));
        _form.Children.Add(_name);
        _form.Children.Add(_ids);
        _form.Children.Add(_secretLabel);
        _form.Children.Add(_secret);
        _form.Children.Add(_file);
        _form.Children.Add(_fileHint);
        _form.Children.Add(_error);
        _form.Children.Add(buttons);
        _formBox.Child = _form;

        var layout = new StackPanel();
        layout.Children.Add(_header);
        _choiceFrame.Child = _choice;
        layout.Children.Add(_choiceFrame);
        layout.Children.Add(_none);
        layout.Children.Add(_purpose);
        layout.Children.Add(_removed);
        layout.Children.Add(_noticeBox);
        layout.Children.Add(_missingBox);
        layout.Children.Add(_formBox);
        layout.Children.Add(_also);
        Content = layout;

        _choice.SelectionChanged += (_, _) => OnChosen();
        _noneAdd.Click += (_, _) => OpenForm();
        _missingLink.Click += (_, _) =>
        {
            if (AccountId is { } id)
            {
                Accounts?.Show(id);
            }
        };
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
    /// two, such as "Issuer ID" and "Key ID". An ID that is named here has to be entered, unless
    /// <see cref="OptionalIdLabels"/> names it too. Left out, the
    /// field asks for a first and a second ID, and neither has to be there.
    /// </summary>
    public IReadOnlyList<string>? IdLabels
    {
        get => GetValue(IdLabelsProperty);
        set => SetValue(IdLabelsProperty, value);
    }

    /// <summary>
    /// Which of the <see cref="IdLabels"/> may be left empty, such as "Issuer ID" for App Store Connect,
    /// where a key of one person has none. The form marks them as optional. Left out, every ID that is
    /// named has to be entered.
    /// </summary>
    public IReadOnlyList<string>? OptionalIdLabels
    {
        get => GetValue(OptionalIdLabelsProperty);
        set => SetValue(OptionalIdLabelsProperty, value);
    }

    /// <summary>
    /// What stands above the field, beside the kind that is asked for: "Account" unless it is called
    /// something else. Empty where the field stands beside a title of its own, as in a row of options.
    /// </summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>
    /// What the account is needed for, in a sentence: "Git needs an account to read your repositories."
    /// It stands below the field while no account is chosen.
    /// </summary>
    public string? Purpose
    {
        get => GetValue(PurposeProperty);
        set => SetValue(PurposeProperty, value);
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
        else if (change.Property == KindProperty || change.Property == IdLabelsProperty || change.Property == OptionalIdLabelsProperty)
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

            // The tick in the list goes with what is chosen.
            Fill();
        }
        else if (change.Property == LabelProperty || change.Property == PurposeProperty)
        {
            Show();
        }
    }

    private static TextBlock Line(string name, string? text) =>
        new() { Name = name, Text = text, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), IsVisible = false };

    private static TextBlock FieldLabel(string? text)
    {
        var label = new TextBlock { Text = text, Margin = new Thickness(0, 8, 0, 4) };
        label.Bind(ThemeProperty, label.GetResourceObservable("Overlay.FormLabel"));
        return label;
    }

    private static void Muted(TextBlock text) => text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable("Overlay.TextMuted"));

    /// <summary>Something to click that reads as a word, not as a button.</summary>
    private static Button Link(string name, string text)
    {
        var link = new Button
        {
            Name = name,
            Content = text,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
            Template = new FuncControlTemplate<Button>((button, scope) => new ContentPresenter
            {
                Name = "PART_ContentPresenter",
                Background = Brushes.Transparent,
                [!ContentPresenter.ContentProperty] = button[!ContentProperty],
            }.RegisterInNameScope(scope)),
        };
        link.Bind(ForegroundProperty, link.GetResourceObservable("Overlay.Accent"));
        return link;
    }

    /// <summary>A small sign in front of a line: of a kind of account, or drawn from the path it is given.</summary>
    private static Control Sign(string? path, string colour, AccountKind kind, out AccountKindIcon? icon)
    {
        Control sign;
        if (path is null)
        {
            sign = icon = new AccountKindIcon { Kind = kind };
        }
        else
        {
            icon = null;
            var drawn = new Path { Data = Geometry.Parse(path), Width = 16, Height = 16, StrokeThickness = 1.2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round };
            drawn.Bind(Shape.StrokeProperty, drawn.GetResourceObservable(colour));
            sign = drawn;
        }

        if (sign is AccountKindIcon kindIcon)
        {
            kindIcon.Bind(ForegroundProperty, kindIcon.GetResourceObservable(colour));
        }

        sign.Margin = new Thickness(0, 0, 8, 0);
        sign.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(sign, Dock.Left);
        return sign;
    }

    /// <summary>Something the field has to say about the account that is chosen, set apart from it.</summary>
    private static Border Box(string name, string sign, string surface, string colour, TextBlock text, Button? link)
    {
        var content = new DockPanel();
        if (link is not null)
        {
            DockPanel.SetDock(link, Dock.Right);
            link.Margin = new Thickness(12, 0, 0, 0);
            content.Children.Add(link);
        }

        content.Children.Add(Sign(sign, colour, default, out _));
        content.Children.Add(text);
        var box = new Border { Name = name, IsVisible = false, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(10, 7), CornerRadius = new CornerRadius(6), Child = content };
        box.Bind(Border.BackgroundProperty, box.GetResourceObservable(surface));
        return box;
    }

    private static Control Row(Entry? entry, bool withTick)
    {
        var row = new DockPanel();
        if (entry is null)
        {
            return row;
        }

        if (withTick && entry.IsChosen)
        {
            var tick = new Path { Name = "Tick", Data = Geometry.Parse(CheckSign), Width = 16, Height = 16, StrokeThickness = 1.4, Margin = new Thickness(12, 0, 0, 0) };
            tick.Bind(Shape.StrokeProperty, tick.GetResourceObservable("Overlay.Accent"));
            DockPanel.SetDock(tick, Dock.Right);
            row.Children.Add(tick);
        }

        var title = new TextBlock { Text = entry.Title, VerticalAlignment = VerticalAlignment.Center };
        if (entry.Id is null)
        {
            // What adds an account is no account, and reads as something to do.
            title.Bind(TextBlock.ForegroundProperty, title.GetResourceObservable("Overlay.Accent"));
        }
        else
        {
            row.Children.Add(Sign(null, "Overlay.TextMuted", entry.Kind, out _));
        }

        row.Children.Add(title);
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

    // Whether the ID with this label has to be entered: the IDs of a key file only where the plugin
    // named them, and not those it says may be left out.
    private bool IsNeeded(string label) =>
        Kind != AccountKind.KeyFile
        || (IdLabels is { Count: > 0 } && OptionalIdLabels?.Any(optional => optional.Trim() == label.Trim()) != true);

    /// <summary>The form asks for what the kind has: its IDs, and a secret that is typed or a file that is chosen.</summary>
    private void BuildForm()
    {
        _kind.Text = AccountKinds.Title(Kind);
        _title.Text = $"New {Words(Kind)} account";
        _noneText.Text = $"No {Words(Kind)} account yet";
        if ((_none.Child as DockPanel)?.Children.OfType<AccountKindIcon>().FirstOrDefault() is { } sign)
        {
            sign.Kind = Kind;
        }

        _ids.Children.Clear();
        _idBoxes.Clear();
        var labels = Labels();
        for (var index = 0; index < labels.Count; index++)
        {
            var box = new TextBox { Name = $"IdBox{index + 1}" };
            _idBoxes.Add(box);
            _ids.Children.Add(FieldLabel(IsNeeded(labels[index]) ? labels[index] : $"{labels[index]} (optional)"));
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
        if (_isFilling)
        {
            return;
        }

        if (Accounts is not { } accounts)
        {
            _choice.ItemsSource = null;
            _hasAny = false;
            Show();
            return;
        }

        var all = accounts.All(Kind);

        // Only on a page that is shown: before that, the kind may not be set yet, and no account would seem to fit.
        if (_isAttached && AccountId is { } chosen && all.All(account => account.Id != chosen))
        {
            // The account was removed: whoever stored it learns that there is none any more. That fills the list again.
            _wasRemoved = true;
            SetCurrentValue(AccountIdProperty, null);
            return;
        }

        _hasAny = all.Count > 0;
        _isFilling = true;
        try
        {
            _choice.ItemsSource = (Entry[])[
                .. all.Select(account => new Entry(account.Id, account.Name, account.Kind, account.Id == AccountId)),
                new Entry(null, $"+ New {Words(Kind)} account …", Kind, IsChosen: false)];
        }
        finally
        {
            _isFilling = false;
        }

        Select();
    }

    /// <summary>Shows the account that is chosen, or the line that adds one while the form for a new one is open.</summary>
    private void Select()
    {
        _isFilling = true;
        try
        {
            var entries = _choice.ItemsSource as Entry[];
            _choice.SelectedItem = _formBox.IsVisible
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
        var isAdding = _formBox.IsVisible;
        var chosen = isAdding ? null : Accounts?.Find(AccountId);
        var removed = _wasRemoved && chosen is null && !isAdding;
        _header.IsVisible = Label is { Length: > 0 };
        _label.Text = Label;
        _choiceFrame.IsVisible = _hasAny || isAdding;
        _none.IsVisible = Accounts is not null && !_hasAny && !isAdding;
        _purpose.Text = Purpose;
        _purpose.IsVisible = Purpose is { Length: > 0 } && chosen is null && !isAdding && !removed;
        _removed.IsVisible = removed;
        _also.IsVisible = isAdding;

        // An empty field that lost its account is framed in the colour of what is wrong.
        if (removed && _removedBorder is null)
        {
            _removedBorder = _choiceFrame.Bind(Border.BorderBrushProperty, _choiceFrame.GetResourceObservable("Overlay.Danger"));
        }
        else if (!removed && _removedBorder is not null)
        {
            _removedBorder.Dispose();
            _removedBorder = null;
        }

        _noticeBox.IsVisible = chosen is not null && Accounts?.Recipient is not null;
        _notice.Text = $"{Accounts?.Recipient} gets this account's {Given(Kind)}. Choose one only for a plugin you trust with it.";

        var canShow = Accounts?.CanShow == true;
        _missingBox.IsVisible = chosen is not null && Accounts?.HasSecret(chosen.Id) == false;
        _missingLink.IsVisible = canShow;
        _missing.Text = canShow
            ? "The secret of this account is missing from your system's keyring."
            : "The secret of this account is missing from your system's keyring. Enter it again on the page Accounts.";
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

        _formBox.IsVisible = false;
        Forget();
        if (AccountId == entry.Id)
        {
            Select();
        }
        else
        {
            SetCurrentValue(AccountIdProperty, entry.Id);
        }
    }

    private void OpenForm()
    {
        _formBox.IsVisible = true;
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
        if (Kind == AccountKind.KeyFile)
        {
            for (var index = 0; index < ids.Count; index++)
            {
                if (ids[index].Length == 0 && IsNeeded(labels[index]))
                {
                    Fail($"Enter the {labels[index]}.");
                    return;
                }
            }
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

        _formBox.IsVisible = false;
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
        _formBox.IsVisible = false;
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
    private sealed record Entry(string? Id, string Title, AccountKind Kind, bool IsChosen);
}

using System.Collections.ObjectModel;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;

namespace Meerkat.App.SettingsUi;

/// <summary>An option of a widget as a row of its settings page.</summary>
public abstract class OptionRowViewModel(WidgetOption option) : ObservableObject
{
    /// <summary>Told after the user set the option, so that the page reads every row anew.</summary>
    internal Action? Changed { get; set; }

    public string Title => option.Title;

    public string? Hint => option.Hint;

    public bool IsAdvanced => option.IsAdvanced;

    /// <summary>False for an option that cannot be set right now; its row is left out.</summary>
    public bool IsAvailable => option.IsAvailable?.Invoke() ?? true;

    /// <summary>True while the value is not the one of a widget nobody configured.</summary>
    public abstract bool DiffersFromDefault { get; }

    /// <summary>Only what is folded away is marked: there the mark is what keeps a change from being forgotten.</summary>
    public bool IsChanged => IsAdvanced && DiffersFromDefault;

    public abstract void Reset();

    /// <summary>Reads everything again that the widget decides: the value, and whether the option is there.</summary>
    public virtual void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>Something that is on or off.</summary>
public sealed class ToggleRowViewModel(WidgetToggleOption option) : OptionRowViewModel(option)
{
    public bool Value
    {
        get => option.Get();
        set
        {
            if (value != option.Get())
            {
                option.Set(value);
                Changed?.Invoke();
            }
        }
    }

    public override bool DiffersFromDefault => option.Get() != option.Default;

    public override void Reset() => option.Set(option.Default);
}

/// <summary>One of the answers of a choice, as a button of its own.</summary>
public sealed class ChoiceItemViewModel(WidgetChoice choice, ChoiceRowViewModel row) : ObservableObject
{
    public string Id => choice.Id;

    public string Title => choice.Title;

    /// <summary>Only reacts to being chosen; that the others are not follows from the row.</summary>
    public bool IsSelected
    {
        get => row.SelectedId == Id;
        set
        {
            if (value)
            {
                row.SelectedId = Id;
            }
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

/// <summary>One of a few answers.</summary>
public sealed class ChoiceRowViewModel : OptionRowViewModel
{
    // More than this many do not fit side by side next to the title.
    private const int MaxSideBySide = 3;

    private readonly WidgetChoiceOption _option;

    public ChoiceRowViewModel(WidgetChoiceOption option)
        : base(option)
    {
        _option = option;
        Choices = [.. option.Choices.Select(choice => new ChoiceItemViewModel(choice, this))];
    }

    public IReadOnlyList<ChoiceItemViewModel> Choices { get; }

    /// <summary>True for few answers, which are buttons side by side; more are a list to pick from.</summary>
    public bool IsSideBySide => Choices.Count <= MaxSideBySide;

    public bool IsList => !IsSideBySide;

    public string SelectedId
    {
        get => _option.Get();
        set
        {
            if (value != _option.Get())
            {
                _option.Set(value);
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The answer the list shows; null where the widget stored one the option does not name.</summary>
    public ChoiceItemViewModel? Selected
    {
        get => Choices.FirstOrDefault(choice => choice.Id == SelectedId);
        set
        {
            // A list that is rebuilt reports null in between; that is not an answer.
            if (value is not null)
            {
                SelectedId = value.Id;
            }
        }
    }

    public override bool DiffersFromDefault => _option.Get() != _option.Default;

    public override void Reset() => _option.Set(_option.Default);

    public override void Refresh()
    {
        base.Refresh();
        foreach (var choice in Choices)
        {
            choice.Refresh();
        }
    }
}

/// <summary>Something that is typed. What was typed is handed over when the field is left, not at every key.</summary>
public sealed partial class TextRowViewModel(WidgetTextOption option) : OptionRowViewModel(option)
{
    /// <summary>What stands in the field, which may not be stored yet, or not at all if it was refused.</summary>
    [ObservableProperty]
    private string _text = option.Get();

    /// <summary>What is wrong with what was typed, as the widget says it; null once it is stored.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public string? Placeholder => option.Placeholder;

    public bool IsCode => option.IsCode;

    public bool HasError => Error is not null;

    public override bool DiffersFromDefault => option.Get() != option.Default;

    /// <summary>Hands what was typed to the widget, which stores it or says why not.</summary>
    [RelayCommand]
    private void Commit()
    {
        if (Text == option.Get())
        {
            Error = null;
            return;
        }

        Error = option.Set(Text);
        if (Error is null)
        {
            Changed?.Invoke();
        }
    }

    public override void Reset()
    {
        Error = option.Set(option.Default);
        Text = option.Get();
    }

    public override void Refresh()
    {
        // What was refused stays in the field with what is wrong with it, for the user to correct.
        if (Error is null)
        {
            Text = option.Get();
        }

        base.Refresh();
    }
}

/// <summary>An account for a widget that needs an access token, chosen from those the user entered.</summary>
public sealed class AccountRowViewModel(WidgetAccountOption option, IMeerkatAccounts? accounts) : OptionRowViewModel(option)
{
    /// <summary>Where the field takes the accounts from; null where the page is shown without any, and the field offers nothing then.</summary>
    public IMeerkatAccounts? Accounts => accounts;

    /// <summary>Which kind of account the widget needs; the field offers no other.</summary>
    public AccountKind Kind => option.Kind;

    /// <summary>What the IDs of a key file are called, where the widget names them.</summary>
    public IReadOnlyList<string>? IdLabels => option.IdLabels;

    public IReadOnlyList<string>? OptionalIdLabels => option.OptionalIdLabels;

    public string? AccountId
    {
        get => option.Get();
        set
        {
            if (value != option.Get())
            {
                option.Set(value);
                Changed?.Invoke();
            }
        }
    }

    // Which account is used is no value that has a default: setting the rest back leaves the access as it is.
    public override bool DiffersFromDefault => false;

    public override void Reset()
    {
    }
}

/// <summary>Something to press: a button that answers with a line, or a link that opens a page in the browser.</summary>
public sealed partial class ActionRowViewModel(WidgetActionOption option, Action<Uri>? openUrl) : OptionRowViewModel(option)
{
    private CancellationTokenSource? _running;

    /// <summary>What the action came to; null before it ran, and again once something on the page changed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    [NotifyPropertyChangedFor(nameof(ResultText))]
    [NotifyPropertyChangedFor(nameof(IsGood))]
    [NotifyPropertyChangedFor(nameof(IsBad))]
    private WidgetActionResult? _result;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRun))]
    private bool _isRunning;

    public string Label => option.Label;

    /// <summary>What the link says: that it leaves Meerkat is said by the arrow.</summary>
    public string LinkLabel => $"{option.Label} ↗";

    /// <summary>True for an action that only opens an address; it is drawn as a link and has no result.</summary>
    public bool IsLink => option.Run is null && option.Url is not null;

    public bool IsButton => option.Run is not null;

    public bool CanRun => !IsRunning;

    /// <summary>False for a result that says nothing, such as that of an action that is simply done.</summary>
    public bool HasResult => Result is { Message.Length: > 0 };

    public string? ResultText => Result?.Message;

    public bool IsGood => Result is { Succeeded: true };

    public bool IsBad => Result is { Succeeded: false };

    /// <summary>What ran last, for whoever waits for it.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    // An action sets nothing, so there is nothing to set back.
    public override bool DiffersFromDefault => false;

    [RelayCommand]
    private void Run()
    {
        if (option.Run is not null && !IsRunning)
        {
            Running = RunAsync(option.Run);
        }
    }

    [RelayCommand]
    private void Open()
    {
        if (option.Url is { } url)
        {
            openUrl?.Invoke(url);
        }
    }

    public override void Reset()
    {
    }

    // What the action said may no longer hold once something on the page changed, so it is taken away.
    public override void Refresh()
    {
        if (!IsRunning)
        {
            Result = null;
        }

        base.Refresh();
    }

    /// <summary>Ends what still runs; the page is going away.</summary>
    internal void Cancel() => _running?.Cancel();

    private async Task RunAsync(Func<CancellationToken, Task<WidgetActionResult>> run)
    {
        var running = _running = new CancellationTokenSource();
        Result = null;
        IsRunning = true;
        try
        {
            Result = await run(running.Token);
        }
        catch (OperationCanceledException) when (running.IsCancellationRequested)
        {
            // The settings were closed while it ran: nobody is there to read an answer.
        }
#pragma warning disable CA1031 // What a plugin throws is told on the page; it must not take the settings down.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Result = WidgetActionResult.Failure(exception.Message);
        }
        finally
        {
            IsRunning = false;
            _running = null;
            running.Dispose();
        }
    }
}

/// <summary>A field of the row that adds an entry to a list: one text of the entry that is being typed.</summary>
public sealed partial class ListFieldViewModel(WidgetListColumn column) : ObservableObject
{
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>What the text is, said in the field while it is empty.</summary>
    public string Placeholder => column.Title;

    public bool IsCode => column.IsCode;
}

/// <summary>An entry of a list, as a row with what removes it.</summary>
public sealed partial class ListEntryViewModel(IReadOnlyList<string> texts, IReadOnlyList<WidgetListColumn> columns, double leadWidth, Action<ListEntryViewModel> remove)
{
    /// <summary>The texts of the entry, one for every column.</summary>
    public IReadOnlyList<string> Texts => texts;

    /// <summary>The first of two texts; null for a list of one column.</summary>
    public string? Lead => columns.Count > 1 ? Text(0) : null;

    /// <summary>The text that takes the room: the last one.</summary>
    public string Main => Text(columns.Count - 1);

    /// <summary>How wide the first of two texts is, so that the entries stand in columns.</summary>
    public double LeadWidth => leadWidth;

    public bool LeadIsCode => columns.Count > 1 && columns[0].IsCode;

    public bool MainIsCode => columns[^1].IsCode;

    [RelayCommand]
    private void Remove() => remove(this);

    // A widget that hands over fewer texts than it named columns leaves the rest empty.
    private string Text(int index) => index < texts.Count ? texts[index] : string.Empty;
}

/// <summary>A list the user edits by typing: its entries, each with what removes it, and a row that adds one.</summary>
public sealed partial class ListRowViewModel : OptionRowViewModel
{
    // A few characters, such as a port; and a text that leaves the other column most of the room.
    private const double ShortWidth = 72;
    private const double LeadWidth = 180;

    private readonly WidgetListOption _option;
    private IReadOnlyList<string>? _removed;

    /// <summary>What is wrong with what was typed, as the widget says it; null once it is stored.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    /// <summary>What was removed last, for as long as it can be put back: "Removed 8080 orders-api".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemoved))]
    private string? _removedText;

    public ListRowViewModel(WidgetListOption option)
        : base(option)
    {
        if (option.Columns.Count is < 1 or > 2)
        {
            throw new NotSupportedException($"The list '{option.Title}' needs one column or two, and names {option.Columns.Count}.");
        }

        _option = option;
        Lead = option.Columns.Count > 1 ? new ListFieldViewModel(option.Columns[0]) : null;
        Main = new ListFieldViewModel(option.Columns[^1]);
        Read();
    }

    public ObservableCollection<ListEntryViewModel> Entries { get; } = [];

    /// <summary>The field for the first of two texts; null for a list of one column.</summary>
    public ListFieldViewModel? Lead { get; }

    /// <summary>The field for the text that takes the room: the last one.</summary>
    public ListFieldViewModel Main { get; }

    public bool HasLead => Lead is not null;

    /// <summary>How wide the first of two columns is, in the entries and in the row that adds one.</summary>
    public double LeadColumnWidth => _option.Columns[0].IsShort ? ShortWidth : LeadWidth;

    public bool HasEntries => Entries.Count > 0;

    public bool HasError => Error is not null;

    public bool HasRemoved => RemovedText is not null;

    // What a list holds is no value that has a default: setting the rest back leaves it as it is.
    public override bool DiffersFromDefault => false;

    /// <summary>Hands what was typed to the widget, which stores it as a new entry or says why not.</summary>
    [RelayCommand]
    private void Add()
    {
        IReadOnlyList<string> texts = Lead is null ? [Main.Text.Trim()] : [Lead.Text.Trim(), Main.Text.Trim()];
        if (texts.All(text => text.Length == 0))
        {
            // Enter in empty fields is no entry, and nothing to complain about either.
            Error = null;
            return;
        }

        Error = _option.Add(texts);
        if (Error is not null)
        {
            // What was refused stays in the fields, for the user to correct.
            return;
        }

        Main.Text = string.Empty;
        if (Lead is not null)
        {
            Lead.Text = string.Empty;
        }

        Forget();
        Changed?.Invoke();
    }

    /// <summary>Puts back what was removed last. It comes back at the end: the widget only knows how to add.</summary>
    [RelayCommand]
    private void Undo()
    {
        if (_removed is not { } removed)
        {
            return;
        }

        Error = _option.Add(removed);
        Forget();
        Changed?.Invoke();
    }

    public override void Reset()
    {
    }

    public override void Refresh()
    {
        Read();
        base.Refresh();
    }

    private void Remove(ListEntryViewModel entry)
    {
        var index = Entries.IndexOf(entry);
        if (index < 0)
        {
            return;
        }

        _option.Remove(index);
        _removed = entry.Texts;
        RemovedText = $"Removed {string.Join(' ', entry.Texts.Where(text => text.Length > 0))}";
        Error = null;
        Changed?.Invoke();
    }

    private void Forget()
    {
        _removed = null;
        RemovedText = null;
    }

    private void Read()
    {
        Entries.Clear();
        foreach (var texts in _option.Get())
        {
            Entries.Add(new ListEntryViewModel(texts, _option.Columns, LeadColumnWidth, Remove));
        }
    }
}

/// <summary>
/// The settings page of a widget, drawn from what the widget says can be set: what the widget draws
/// by itself, then the options most people set, then the options few change, folded away.
/// </summary>
public sealed class WidgetOptionsViewModel : ObservableObject
{
    private readonly List<OptionRowViewModel> _rows;

    /// <param name="accounts">The accounts of the user, for an option that asks for one.</param>
    /// <param name="openUrl">Opens an address in the browser of the user, for an action that is a link.</param>
    public WidgetOptionsViewModel(IWidgetSettings settings, IMeerkatAccounts? accounts = null, Action<Uri>? openUrl = null)
    {
        _rows = [.. settings.Options.Select(option => Row(option, accounts, openUrl))];
        foreach (var row in _rows)
        {
            row.Changed = Refresh;
        }

        Options = [.. _rows.Where(row => !row.IsAdvanced)];
        AdvancedOptions = [.. _rows.Where(row => row.IsAdvanced)];
        Section = settings.CreateSection();
        OptionsTitle = settings.OptionsTitle?.ToUpperInvariant();
        Advanced = new AdvancedSettingsViewModel(
            () => [.. AdvancedOptions.Where(row => row.IsAvailable).Select(row => row.DiffersFromDefault)],
            Reset);

        // The widget lives as long as Meerkat, this page as long as the settings window: the widget must not keep it alive.
        RefreshWhenChanged(settings, new WeakReference<WidgetOptionsViewModel>(this));
        if (accounts is not null)
        {
            // An account that was renewed or removed changes what an option says of it, and what an action found.
            RefreshWhenChanged(accounts, new WeakReference<WidgetOptionsViewModel>(this));
        }
    }

    /// <summary>What most people set, shown at once.</summary>
    public IReadOnlyList<OptionRowViewModel> Options { get; }

    /// <summary>What few change, folded away.</summary>
    public IReadOnlyList<OptionRowViewModel> AdvancedOptions { get; }

    /// <summary>What the widget draws by itself; null for a widget that only has options.</summary>
    public Control? Section { get; }

    public AdvancedSettingsViewModel Advanced { get; }

    public bool HasOptions => Options.Any(row => row.IsAvailable);

    public bool HasAdvancedOptions => AdvancedOptions.Any(row => row.IsAvailable);

    public bool HasSection => Section is not null;

    /// <summary>The heading above the options in view, in capitals as the headings of a section are; null for none.</summary>
    public string? OptionsTitle { get; }

    /// <summary>A heading over no options would be a heading over nothing.</summary>
    public bool HasOptionsTitle => OptionsTitle is not null && HasOptions;

    /// <summary>False for a widget that says it has settings and then names none.</summary>
    public bool HasContent => _rows.Count > 0 || HasSection;

    private static OptionRowViewModel Row(WidgetOption option, IMeerkatAccounts? accounts, Action<Uri>? openUrl) => option switch
    {
        WidgetToggleOption toggle => new ToggleRowViewModel(toggle),
        WidgetChoiceOption choice => new ChoiceRowViewModel(choice),
        WidgetTextOption text => new TextRowViewModel(text),
        WidgetAccountOption account => new AccountRowViewModel(account, accounts),
        WidgetActionOption action => Action(action, openUrl),
        WidgetListOption list => new ListRowViewModel(list),
        _ => throw new NotSupportedException($"The settings cannot draw an option of the kind {option.GetType().Name}."),
    };

    private static ActionRowViewModel Action(WidgetActionOption action, Action<Uri>? openUrl) =>
        (action.Run is null) == (action.Url is null)
            ? throw new NotSupportedException($"The action '{action.Title}' needs either Run or Url, and not both.")
            : new ActionRowViewModel(action, openUrl);

    private static void RefreshWhenChanged(IWidgetSettings settings, WeakReference<WidgetOptionsViewModel> page)
    {
        settings.Changed += OnChanged;

        void OnChanged(object? sender, EventArgs e)
        {
            if (page.TryGetTarget(out var alive))
            {
                alive.Refresh();
            }
            else
            {
                settings.Changed -= OnChanged;
            }
        }
    }

    private static void RefreshWhenChanged(IMeerkatAccounts accounts, WeakReference<WidgetOptionsViewModel> page)
    {
        accounts.Changed += OnChanged;

        void OnChanged(object? sender, EventArgs e)
        {
            if (page.TryGetTarget(out var alive))
            {
                alive.Refresh();
            }
            else
            {
                accounts.Changed -= OnChanged;
            }
        }
    }

    /// <summary>Ends the actions that still run; the settings are being closed.</summary>
    public void Close()
    {
        foreach (var action in _rows.OfType<ActionRowViewModel>())
        {
            action.Cancel();
        }
    }

    // One option may decide whether another is there, so after a change all of them are read again.
    private void Refresh()
    {
        foreach (var row in _rows)
        {
            row.Refresh();
        }

        OnPropertyChanged(nameof(HasOptions));
        OnPropertyChanged(nameof(HasOptionsTitle));
        OnPropertyChanged(nameof(HasAdvancedOptions));
        Advanced.Refresh();
    }

    private void Reset()
    {
        foreach (var row in AdvancedOptions.Where(row => row.IsAvailable))
        {
            row.Reset();
        }

        Refresh();
    }
}

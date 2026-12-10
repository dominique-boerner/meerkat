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

/// <summary>
/// The settings page of a widget, drawn from what the widget says can be set: what the widget draws
/// by itself, then the options most people set, then the options few change, folded away.
/// </summary>
public sealed class WidgetOptionsViewModel : ObservableObject
{
    private readonly List<OptionRowViewModel> _rows;

    /// <param name="accounts">The accounts of the user, for an option that asks for one.</param>
    public WidgetOptionsViewModel(IWidgetSettings settings, IMeerkatAccounts? accounts = null)
    {
        _rows = [.. settings.Options.Select(option => Row(option, accounts))];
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

    private static OptionRowViewModel Row(WidgetOption option, IMeerkatAccounts? accounts) => option switch
    {
        WidgetToggleOption toggle => new ToggleRowViewModel(toggle),
        WidgetChoiceOption choice => new ChoiceRowViewModel(choice),
        WidgetTextOption text => new TextRowViewModel(text),
        WidgetAccountOption account => new AccountRowViewModel(account, accounts),
        _ => throw new NotSupportedException($"The settings cannot draw an option of the kind {option.GetType().Name}."),
    };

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

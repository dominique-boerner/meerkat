using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;

namespace Meerkat.Widgets.Server.ViewModels;

/// <summary>What the menu of a machine shows at the moment.</summary>
public enum MachineMenuStage
{
    /// <summary>The list of what can be done.</summary>
    Menu,

    /// <summary>Something is chosen before the action runs.</summary>
    Pick,

    /// <summary>The action asks before it runs.</summary>
    Confirm,

    Running,

    /// <summary>How the action ended.</summary>
    Result,
}

/// <summary>One entry of the menu of a machine.</summary>
public sealed class MachineMenuItem(WidgetMachineAction action, bool isDanger = false)
{
    public WidgetMachineAction Action { get; } = action;

    public string Title => Action.Title;

    /// <summary>What happens before the action runs, so that choosing it holds no surprise.</summary>
    public string? Hint => Action.Chooser is not null ? "choose" : Action.Confirm is not null && !IsDanger ? "asks first" : null;

    /// <summary>For what takes something away: shown in red.</summary>
    public bool IsDanger { get; } = isDanger;

    /// <summary>Chooses the entry in the menu it is listed in; set by that menu.</summary>
    public ICommand? Choose { get; set; }
}

/// <summary>One of the things an action can be applied to, with the button that chooses it.</summary>
public sealed record MachineChoiceItem(WidgetMachineChoice Choice, string ChooseText, ICommand Pick)
{
    public string Title => Choice.Title;

    public string? Hint => Choice.Hint;
}

/// <summary>Entries of the menu that belong together: those of Meerkat, or those of one plugin.</summary>
/// <param name="Title">The plugin the entries come from; null for those of Meerkat.</param>
/// <param name="HasLine">A line sets the group apart from the one before it.</param>
public sealed record MachineMenuGroup(string? Title, IReadOnlyList<MachineMenuItem> Items, bool HasLine = true)
{
    public bool HasTitle => Title is not null;
}

/// <summary>
/// The menu on the card of a machine: what Meerkat offers for it, and what plugins added. An action
/// that asks or has something chosen does so in the same place, and how it ended is shown there too.
/// </summary>
public sealed partial class MachineMenuViewModel(TimeProvider timeProvider) : ObservableObject
{
    /// <summary>Past this many choices a field to filter them is shown.</summary>
    public const int ChoicesWithoutFilter = 5;

    /// <summary>How long a result that is no failure stays.</summary>
    public static readonly TimeSpan SuccessStays = TimeSpan.FromSeconds(4);

    private MachineMenuItem? _item;
    private WidgetMachineChoice? _choice;
    private IReadOnlyList<MachineChoiceItem> _choices = [];
    private int _run;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCardLine))]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMenu), nameof(IsPick), nameof(IsConfirm), nameof(IsRunning), nameof(IsResult), nameof(CanGoBack), nameof(ShowsCardLine), nameof(CardLine))]
    private MachineMenuStage _stage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    private IReadOnlyList<MachineMenuGroup> _groups = [];

    /// <summary>The action the menu is busy with; shown as the heading of all but the list.</summary>
    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _question = string.Empty;

    [ObservableProperty]
    private string _detail = string.Empty;

    [ObservableProperty]
    private string _confirmText = string.Empty;

    [ObservableProperty]
    private bool _isDanger;

    [ObservableProperty]
    private bool _isLoading;

    /// <summary>What is said above the choices, or while they are loaded.</summary>
    [ObservableProperty]
    private string _pickText = string.Empty;

    [ObservableProperty]
    private string? _pickDetails;

    [ObservableProperty]
    private IReadOnlyList<MachineChoiceItem> _visibleChoices = [];

    [ObservableProperty]
    private bool _showsFilter;

    [ObservableProperty]
    private string _filter = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CardLine))]
    private string _runningText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CardLine))]
    private string _resultMessage = string.Empty;

    [ObservableProperty]
    private string? _resultDetail;

    [ObservableProperty]
    private bool _isFailure;

    public bool IsMenu => Stage == MachineMenuStage.Menu;

    public bool IsPick => Stage == MachineMenuStage.Pick;

    public bool IsConfirm => Stage == MachineMenuStage.Confirm;

    public bool IsRunning => Stage == MachineMenuStage.Running;

    public bool IsResult => Stage == MachineMenuStage.Result;

    /// <summary>False for an action started from the card or the search: there is no list to go back to.</summary>
    public bool CanGoBack => Stage is MachineMenuStage.Pick or MachineMenuStage.Confirm && Groups.Count > 0;

    /// <summary>With the menu closed the card itself says what runs, and how it ended.</summary>
    public bool ShowsCardLine => !IsOpen && Stage is MachineMenuStage.Running or MachineMenuStage.Result;

    public string CardLine => Stage == MachineMenuStage.Running ? RunningText : ResultMessage;

    /// <summary>Cancelled when the widget stops; ends the loading of choices.</summary>
    public CancellationToken Stopped { get; set; }

    /// <summary>Shows the menu with what is offered now. One that is busy is shown as it is.</summary>
    public void Open(IReadOnlyList<MachineMenuGroup> groups)
    {
        if (Stage is MachineMenuStage.Menu or MachineMenuStage.Pick or MachineMenuStage.Confirm)
        {
            foreach (var item in groups.SelectMany(group => group.Items))
            {
                item.Choose = ChooseCommand;
            }

            Groups = groups;
            Stage = MachineMenuStage.Menu;
        }

        IsOpen = true;
    }

    /// <summary>Starts an action from outside the menu; the menu opens only if the action has something to ask.</summary>
    [RelayCommand]
    private Task StartAsync(MachineMenuItem item)
    {
        if (Stage is MachineMenuStage.Running)
        {
            IsOpen = true;
            return Task.CompletedTask;
        }

        Groups = [];
        return ChooseAsync(item);
    }

    [RelayCommand]
    private async Task ChooseAsync(MachineMenuItem item)
    {
        _run++;
        _item = item;
        _choice = null;
        Title = item.Title;
        IsDanger = item.IsDanger;
        if (item.Action.Chooser is not { } chooser)
        {
            await ConfirmOrRunAsync();
            return;
        }

        var run = _run;
        _choices = [];
        VisibleChoices = [];
        ShowsFilter = false;
        Filter = string.Empty;
        PickDetails = null;
        PickText = chooser.LoadingText;
        IsLoading = true;
        Stage = MachineMenuStage.Pick;
        IsOpen = true;
        try
        {
            var choices = await chooser.Load(Stopped);
            if (run != _run)
            {
                return;
            }

            _choices = [.. choices.Choices.Select(choice => new MachineChoiceItem(choice, chooser.ChooseText, PickCommand))];
            PickText = choices.Text;
            PickDetails = choices.Details;
            ShowsFilter = _choices.Count > ChoicesWithoutFilter;
            VisibleChoices = _choices;
            IsLoading = false;
        }
        catch (OperationCanceledException) when (Stopped.IsCancellationRequested)
        {
            // The widget stopped while the choices were loaded.
        }
        catch (Exception exception)
        {
            if (run == _run)
            {
                IsLoading = false;
                ShowResult(WidgetActionResult.Failure($"{item.Title} could not be prepared", exception.Message));
            }
        }
    }

    [RelayCommand]
    private Task PickAsync(WidgetMachineChoice choice)
    {
        _choice = choice;
        return ConfirmOrRunAsync();
    }

    [RelayCommand]
    private Task ConfirmAsync() => RunAsync();

    /// <summary>Back to the list from a question or a choice.</summary>
    [RelayCommand]
    private void Back()
    {
        _run++;
        Stage = MachineMenuStage.Menu;
        IsOpen = Groups.Count > 0;
    }

    [RelayCommand]
    private Task RetryAsync() => _item is null ? Task.CompletedTask : RunAsync();

    /// <summary>Closes the menu. A result goes with it; what still runs is followed on the card.</summary>
    [RelayCommand]
    private void Close()
    {
        if (Stage != MachineMenuStage.Running)
        {
            _run++;
            Stage = MachineMenuStage.Menu;
        }

        IsOpen = false;
    }

    /// <summary>Shows the menu again from the line on the card.</summary>
    [RelayCommand]
    private void Show() => IsOpen = true;

    partial void OnIsOpenChanged(bool value)
    {
        // Closed by a click elsewhere: a question that was not answered is not kept.
        if (!value && Stage is MachineMenuStage.Pick or MachineMenuStage.Confirm)
        {
            _run++;
            Stage = MachineMenuStage.Menu;
        }
    }

    partial void OnFilterChanged(string value)
    {
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        VisibleChoices = words.Length == 0
            ? _choices
            : [.. _choices.Where(choice => words.All(word =>
                choice.Title.Contains(word, StringComparison.OrdinalIgnoreCase)
                || (choice.Hint?.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false)))];
    }

    private Task ConfirmOrRunAsync()
    {
        if (_item is not { } item)
        {
            return Task.CompletedTask;
        }

        WidgetActionConfirmation? confirmation;
        try
        {
            confirmation = item.Action.Confirm?.Invoke(_choice);
        }
        catch (Exception exception)
        {
            ShowResult(WidgetActionResult.Failure($"{item.Title} could not be prepared", exception.Message));
            return Task.CompletedTask;
        }

        if (confirmation is null)
        {
            return RunAsync();
        }

        Question = confirmation.Question;
        Detail = confirmation.Detail;
        ConfirmText = confirmation.ConfirmText;
        Stage = MachineMenuStage.Confirm;
        IsOpen = true;
        return Task.CompletedTask;
    }

    private async Task RunAsync()
    {
        if (_item is not { } item || Stage == MachineMenuStage.Running)
        {
            return;
        }

        var run = ++_run;
        WidgetActionResult result;
        try
        {
            IsFailure = false;
            RunningText = item.Action.RunningText?.Invoke(_choice) ?? $"{item.Title.TrimEnd('…', ' ', '.')} …";
            Stage = MachineMenuStage.Running;

            // Not cancelled when the user looks elsewhere: what was started is followed to its end.
            result = await item.Action.Run(_choice, CancellationToken.None);
        }
        catch (Exception exception)
        {
            result = WidgetActionResult.Failure($"{item.Title} failed", exception.Message);
        }

        if (run == _run)
        {
            ShowResult(result);
        }
    }

    private void ShowResult(WidgetActionResult result)
    {
        var run = ++_run;
        if (string.IsNullOrWhiteSpace(result.Message))
        {
            // Nothing to say: what the action did is seen on the card.
            Stage = MachineMenuStage.Menu;
            IsOpen = false;
            return;
        }

        ResultMessage = result.Message;
        ResultDetail = string.IsNullOrWhiteSpace(result.Detail) ? null : result.Detail;
        IsFailure = !result.Succeeded;
        Stage = MachineMenuStage.Result;
        if (result.Succeeded)
        {
            _ = ForgetLaterAsync(run);
        }
    }

    /// <summary>A failure stays until the user closes it; good news goes on its own.</summary>
    private async Task ForgetLaterAsync(int run)
    {
        try
        {
            await Task.Delay(SuccessStays, timeProvider, Stopped);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (run == _run && Stage == MachineMenuStage.Result)
        {
            Stage = MachineMenuStage.Menu;
            IsOpen = false;
        }
    }
}

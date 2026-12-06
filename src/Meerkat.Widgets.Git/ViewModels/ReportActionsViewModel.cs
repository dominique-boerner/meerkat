using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;

namespace Meerkat.Widgets.Git.ViewModels;

/// <summary>
/// An action a plugin offers on the report of a run, as its row shows it: the button, and what the
/// action last said. It is a picture of one moment; the widget makes a new one whenever something changed.
/// </summary>
public sealed partial class ReportActionViewModel(WidgetReportAction action, Func<CancellationToken> cancellation)
{
    public string Id => action.Id;

    public string Label => action.Label;

    /// <summary>The plugin the action comes from; its entries are listed under this name.</summary>
    public string Owner => action.Owner;

    /// <summary>Whose answer the user gets, as the tooltip of the button.</summary>
    public string OwnerText => $"From the plugin {action.Owner}";

    /// <summary>False from the click until the answer, which may take a minute.</summary>
    public bool IsIdle => !action.IsRunning;

    public string ButtonText => action.IsRunning ? "Working …" : action.Label;

    /// <summary>An action that said nothing, as one that opened something, leaves nothing to show.</summary>
    public bool HasResult => action.Result?.Message is not null;

    public string? Message => action.Result?.Message;

    public string? Detail => action.Result?.Detail;

    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    public bool IsFailure => action.Result is { Succeeded: false };

    /// <summary>Says above the answer who gave it: "Why? · Acme.Hints".</summary>
    public string SourceText => $"{action.Label} · {action.Owner}";

    /// <summary>What the row says while the action runs, as the menu it was chosen in is closed by then.</summary>
    public string RunningText => $"{action.Label} · {action.Owner} · working …";

    // The answer reaches the row through the change the shell reports, also the row that replaced this one meanwhile.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RunAsync() => action.Run(cancellation());

    [RelayCommand]
    private void Dismiss() => action.Dismiss();
}

/// <summary>
/// What a row shows about the report of its run: the actions plugins offer on it, and what they said.
/// The widget keeps it up to date; a row only carries it.
/// </summary>
/// <param name="reportId">The id of the report the row is about; null for a row without a failed run.</param>
public sealed partial class ReportActionsViewModel(string? reportId) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Results))]
    [NotifyPropertyChangedFor(nameof(HasResults))]
    [NotifyPropertyChangedFor(nameof(Running))]
    private IReadOnlyList<ReportActionViewModel> _actions = [];

    public string? ReportId { get; } = reportId;

    /// <summary>The actions that have said something that was not put away yet.</summary>
    public IReadOnlyList<ReportActionViewModel> Results => [.. Actions.Where(action => action.HasResult)];

    public bool HasResults => Results.Count > 0;

    /// <summary>The actions that were chosen and have not answered yet.</summary>
    public IReadOnlyList<ReportActionViewModel> Running => [.. Actions.Where(action => !action.IsIdle)];
}

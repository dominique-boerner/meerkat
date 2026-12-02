using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.Abstractions;

namespace Meerkat.Widgets.Git.ViewModels;

/// <summary>
/// What a row shows about the report of its run: the button that asks another widget to look into it,
/// and what that widget found. The widget keeps it up to date; a row only carries it.
/// </summary>
/// <param name="reportId">The id of the report the row is about; null for a row without a run.</param>
public sealed partial class ExplanationViewModel(string? reportId) : ObservableObject
{
    /// <summary>What another widget found out, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFinding))]
    private WidgetFinding? _finding;

    /// <summary>The word on the button, from the widget that offers to explain; null while nobody can be asked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAsk))]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    private string? _label;

    /// <summary>True from the request until its answer, which may take a minute.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    /// <summary>How asking went, where it brought no finding.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? _note;

    public string? ReportId { get; } = reportId;

    public bool CanAsk => Label is not null;

    public bool IsIdle => !IsBusy;

    public string? ButtonText => IsBusy ? "Looking …" : Label;

    public bool HasNote => Note is not null;

    public bool HasFinding => Finding is not null;
}

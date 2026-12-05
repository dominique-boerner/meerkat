using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.Abstractions;

namespace Meerkat.Widgets.Server.ViewModels;

/// <summary>One choice on a card, for an action that is applied to something chosen first.</summary>
public sealed record MachineChoiceViewModel(MachineActionPrompt Prompt, WidgetMachineChoice Choice)
{
    public string Title => Choice.Title;

    public string? Hint => Choice.Hint;

    public string ChooseText => Prompt.ChooseText;
}

/// <summary>
/// What the card of a machine shows while an action of another widget is prepared: what there is to
/// choose from, and the question before it runs.
/// </summary>
public sealed partial class MachineActionPrompt(HostViewModel host, WidgetMachineActionOffer offer) : ObservableObject
{
    [ObservableProperty]
    private string _text = offer.Action.Chooser?.LoadingText ?? string.Empty;

    [ObservableProperty]
    private string? _details;

    [ObservableProperty]
    private IReadOnlyList<MachineChoiceViewModel> _choices = [];

    /// <summary>What the user is asked; null while choosing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAsking))]
    [NotifyPropertyChangedFor(nameof(Question))]
    [NotifyPropertyChangedFor(nameof(QuestionDetail))]
    [NotifyPropertyChangedFor(nameof(ConfirmText))]
    private WidgetActionConfirmation? _confirmation;

    public HostViewModel Host => host;

    public WidgetMachineActionOffer Offer => offer;

    /// <summary>What the question is about; null for an action without choices.</summary>
    public WidgetMachineChoice? Chosen { get; private set; }

    public string ChooseText => offer.Action.Chooser?.ChooseText ?? string.Empty;

    public bool IsAsking => Confirmation is not null;

    public string? Question => Confirmation?.Question;

    public string? QuestionDetail => Confirmation?.Detail;

    public string? ConfirmText => Confirmation?.ConfirmText;

    public void Apply(WidgetMachineChoices choices)
    {
        Choices = [.. choices.Choices.Select(choice => new MachineChoiceViewModel(this, choice))];
        Text = choices.Text;
        Details = choices.Details;
    }

    public void Ask(WidgetMachineChoice? chosen, WidgetActionConfirmation confirmation)
    {
        Chosen = chosen;
        Confirmation = confirmation;
    }
}

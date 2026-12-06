namespace Meerkat.Abstractions;

/// <summary>A machine of the shared list, as the widget that shows it sees it right now.</summary>
/// <param name="Id">The id of the machine in the shared list.</param>
/// <param name="Name">What the user calls it.</param>
/// <param name="IsOnline">Whether it answered when it was last asked.</param>
public sealed record WidgetMachine(string Id, string Name, bool IsOnline);

/// <summary>
/// Something a widget does for one machine. Widgets that show machines offer it where they show that
/// machine, so that the user does not have to look for the widget that can do it.
/// It is what <see cref="IMeerkatMachines.ActionsFor"/> answers; a plugin adds a <see cref="MachineAction"/>
/// through <see cref="IMeerkatMachines.Actions"/> and Meerkat builds this for the machine that is asked about.
/// </summary>
public sealed class WidgetMachineAction
{
    /// <summary>Identifies the action within the widget, the same for every machine.</summary>
    public required string Id { get; init; }

    /// <summary>The entry of the menu, as a request: "Restart service". End it with " …" if something is asked first.</summary>
    public required string Title { get; init; }

    /// <summary>
    /// For what a machine that does not answer needs, such as waking it: the card of such a machine shows
    /// the action as a button of its own with the <see cref="Title"/>, and menus list it before others.
    /// Offer it whether the machine answers or not; the widget that shows the machine knows when the button
    /// is of use.
    /// </summary>
    public bool ShowOnOfflineCard { get; init; }

    /// <summary>
    /// The title in the action search, where the machine is chosen afterwards: "Restart service on a
    /// server". Null keeps the action to the menu of the machine.
    /// </summary>
    public string? SearchTitle { get; init; }

    /// <summary>For an action applied to something that is chosen first; null for one that needs no choice.</summary>
    public WidgetMachineChooser? Chooser { get; init; }

    /// <summary>
    /// Asked before the action runs, with what was chosen or null without a chooser; returning null runs
    /// it at once. Ask for what cannot be undone and for what others would notice.
    /// </summary>
    public Func<WidgetMachineChoice?, WidgetActionConfirmation?>? Confirm { get; init; }

    /// <summary>What is shown with the machine while the action runs: "Restarting the service …".</summary>
    public Func<WidgetMachineChoice?, string>? RunningText { get; init; }

    /// <summary>
    /// Does it. Called on the UI thread. How it ended is shown with the machine: the message of the
    /// result, with its detail below. A result without a message shows nothing. The token is not
    /// cancelled when the user looks elsewhere, as what was started should be followed to its end.
    /// </summary>
    public required Func<WidgetMachineChoice?, CancellationToken, Task<WidgetActionResult>> Run { get; init; }
}

/// <summary>What is chosen on the card of the machine before an action runs.</summary>
public sealed class WidgetMachineChooser
{
    /// <summary>What the card says while the choices are loaded.</summary>
    public required string LoadingText { get; init; }

    /// <summary>The word on the button of each choice, such as "Restart".</summary>
    public required string ChooseText { get; init; }

    /// <summary>
    /// Called on the UI thread when the user chose the action, so it may reach the machine. The token is
    /// cancelled when the widget that shows the machine stops.
    /// </summary>
    public required Func<CancellationToken, Task<WidgetMachineChoices>> Load { get; init; }
}

/// <summary>The choices of a <see cref="WidgetMachineChooser"/>.</summary>
/// <param name="Text">Shown above the choices; without any, it says why there is nothing to choose.</param>
public sealed record WidgetMachineChoices(string Text, IReadOnlyList<WidgetMachineChoice> Choices)
{
    /// <summary>More about a problem, such as what the machine said.</summary>
    public string? Details { get; init; }
}

/// <summary>Something a machine action can be applied to.</summary>
/// <param name="Id">Identifies the choice within the action.</param>
/// <param name="Hint">A short value shown in front of the title, such as a number.</param>
public sealed record WidgetMachineChoice(string Id, string Title, string? Hint = null);

/// <summary>
/// A machine action and who offers it.
/// </summary>
/// <param name="WidgetId">
/// The id of the widget that offers it; for an action added through <see cref="IMeerkatMachines.Actions"/>,
/// the name of the plugin it belongs to.
/// </param>
public sealed record WidgetMachineActionOffer(string WidgetId, WidgetMachineAction Action);

/// <summary>
/// What the running widgets offer for a machine, for a widget that shows machines. Widgets ask the shell
/// for this through constructor injection. To be used on the UI thread. Whoever runs an action asks the
/// user with its <see cref="WidgetMachineAction.Confirm"/> first, and runs it only when the user wants it.
/// </summary>
[Obsolete("Ask IMeerkatApp.Machines instead: its ActionsFor answers the same, and it is the one way plugins reach Meerkat.")]
public interface IWidgetMachineActions
{
    /// <summary>
    /// Raised when <see cref="For"/> may answer differently, which is far more often than it does. Do not
    /// answer it by raising <see cref="IOverlayWidget.StatusChanged"/> unless the status did change.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>The actions for the machine, of widgets that are switched on and work.</summary>
    IReadOnlyList<WidgetMachineActionOffer> For(WidgetMachine machine);
}

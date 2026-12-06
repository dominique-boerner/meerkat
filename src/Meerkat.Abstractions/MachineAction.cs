namespace Meerkat.Abstractions;

/// <summary>
/// Something a plugin does for a machine of the shared list, added through
/// <see cref="IMeerkatMachines.Actions"/>. Widgets that show machines offer it where they show the
/// machine, so that the user does not have to look for the plugin that can do it. It is added once
/// and asked about for every machine; what it is handed says which machine the user chose it on.
/// </summary>
public sealed class MachineAction
{
    /// <summary>Identifies the action among those of the plugin; adding the same id again replaces the earlier one.</summary>
    public required string Id { get; init; }

    /// <summary>The entry of the menu, as a request: "Restart service". End it with " …" if something is asked first.</summary>
    public required string Label { get; init; }

    /// <summary>
    /// Decides whether the action is offered for this machine; without it, it is offered for all.
    /// Called on the UI thread whenever a card or a menu is shown, which is often: answer from what the
    /// plugin already knows and do not reach the machine here. One that throws is taken as a no.
    /// </summary>
    public Func<WidgetMachine, bool>? AppliesTo { get; init; }

    /// <summary>
    /// For what a machine that does not answer needs, such as waking it: the card of such a machine shows
    /// the action as a button of its own with the <see cref="Label"/>, and menus list it before others.
    /// Offer it whether the machine answers or not; the widget that shows the machine knows when the button
    /// is of use.
    /// </summary>
    public bool ShowOnOfflineCard { get; init; }

    /// <summary>
    /// The label in the action search, where the machine is chosen afterwards: "Restart service on a
    /// server". Null keeps the action to the menu of the machine.
    /// </summary>
    public string? SearchLabel { get; init; }

    /// <summary>For an action applied to something that is chosen first; null for one that needs no choice.</summary>
    public MachineChooser? Chooser { get; init; }

    /// <summary>
    /// Asked before the action runs, with what was chosen or null without a chooser; returning null runs
    /// it at once. Ask for what cannot be undone and for what others would notice.
    /// </summary>
    public Func<WidgetMachine, WidgetMachineChoice?, WidgetActionConfirmation?>? Confirm { get; init; }

    /// <summary>What is shown with the machine while the action runs: "Restarting the service …".</summary>
    public Func<WidgetMachine, WidgetMachineChoice?, string>? RunningText { get; init; }

    /// <summary>
    /// Does it. Called on the UI thread. How it ended is shown with the machine: the message of the
    /// result, with its detail below. A result without a message shows nothing; an exception is shown as
    /// a failure. The token is not cancelled when the user looks elsewhere, as what was started should be
    /// followed to its end.
    /// </summary>
    public required Func<WidgetMachine, WidgetMachineChoice?, CancellationToken, Task<WidgetActionResult>> Run { get; init; }
}

/// <summary>What is chosen on the card of the machine before a <see cref="MachineAction"/> runs.</summary>
public sealed class MachineChooser
{
    /// <summary>What the card says while the choices are loaded.</summary>
    public required string LoadingText { get; init; }

    /// <summary>The word on the button of each choice, such as "Restart".</summary>
    public required string ChooseText { get; init; }

    /// <summary>
    /// Called on the UI thread when the user chose the action, so it may reach the machine. The token is
    /// cancelled when the widget that shows the machine stops.
    /// </summary>
    public required Func<WidgetMachine, CancellationToken, Task<WidgetMachineChoices>> Load { get; init; }
}

/// <summary>The place Meerkat opened for the actions of plugins on machines.</summary>
public interface IMachineActions
{
    /// <summary>
    /// Adds an action. It stays for as long as Meerkat runs; dispose what is returned to take it back
    /// earlier, as a widget does when it stops.
    /// </summary>
    IDisposable Add(MachineAction action);
}

/// <summary>What Meerkat opens to plugins about the machines of the shared list.</summary>
public interface IMeerkatMachines
{
    /// <summary>
    /// Raised on the UI thread when <see cref="ActionsFor"/> may answer differently, which is far more
    /// often than it does. Do not answer it by raising <see cref="IOverlayWidget.StatusChanged"/> unless
    /// what the widget shows in the status bar did change.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>
    /// The actions of plugins on a machine. <see cref="MachineAction.AppliesTo"/> is asked when a card or
    /// a menu is shown, <see cref="MachineAction.Run"/> only once the user chose the action.
    /// </summary>
    IMachineActions Actions { get; }

    /// <summary>
    /// The actions offered for a machine, for a widget that shows machines: those added through
    /// <see cref="Actions"/>, and those the running widgets still offer the earlier way. Call it on the
    /// UI thread. Whoever runs an action asks the user with its <see cref="WidgetMachineAction.Confirm"/>
    /// first, and runs it only when the user wants it.
    /// </summary>
    IReadOnlyList<WidgetMachineActionOffer> ActionsFor(WidgetMachine machine);
}

# Actions

An action is what a widget does on request. The shell offers the actions of all widgets in the action search, and the actions for a machine wherever a widget shows that machine.

## Actions of a widget

The shell has a search for actions that opens above any window with a global hotkey. A widget adds
to it by returning `WidgetAction`s, so that the user can act without opening the panel first:

```csharp
public IReadOnlyList<WidgetAction> Actions =>
[
    new()
    {
        Id = "empty-recycle-bin",
        Title = "Empty recycle bin",
        Hint = "1.2 GB",
        Confirm = _ => new WidgetActionConfirmation("Empty the recycle bin?", "This cannot be undone.", "Empty"),
        Run = async (_, cancellationToken) =>
        {
            await EmptyAsync(cancellationToken);
            return WidgetActionResult.Success("The recycle bin is empty");
        },
    },
];
```

`Actions` is read on the UI thread every time the search opens, so the list and its hints may follow
the state of the widget; leave out what is not possible right now, and keep the getter cheap.

- **Targets.** An action that applies to one of several things returns them from `Targets`, in
  groups; the search then asks for one in a second step and hands it to `Run`. A target the action
  cannot be applied to is listed with the reason in `Unavailable`, so that nobody looks for it in
  vain, but cannot be chosen. Identify targets by an id and look them up again in `Run`: time has
  passed since they were listed.
- **Confirmation.** `Confirm` may return a question for what cannot be undone and for what others
  would notice, such as a change on another machine. Do not ask for everything.
- **Result.** `WidgetActionResult.Done` closes the search without a word, for an action whose result
  shows itself, such as a page that opens. `Success` says a sentence that is shown for a moment.
  `Failure` stays until it was read and offers to open the page of the widget, so show the problem
  there too. Await what the action does and report how it really ended, not that it was started.
- **Free text.** One action may set `RunWithText`; it is offered what the user typed when nothing
  matched it. The Notes widget saves such text as a quick note.
- To show the result on your page, ask `IOverlayCommands.ShowWidget` for it.

Write titles as requests ("Restart container") and keep the id stable; the actions used last are
remembered under it.

## Actions for a machine

Some of what a plugin does belongs to one of the machines that are shared between the widgets. Such an
action is offered where the machine is shown: the Server widget puts it into the menu of the machine's
card and into the action search, without knowing anything about the plugin behind it.

The menu opens with the button on the card or a right click. It lists what Meerkat offers for the
machine, then what each plugin added under the name of the plugin, and marks an entry that has
something chosen ("choose") or asks first ("asks first"). What an action asks, the choices it offers
and how it ended are shown in that menu; with the menu closed, the card says what runs and what went
wrong. `samples/Meerkat.Plugins.MachineDemo` adds one action of each kind and reaches no machine, to
see all of that without writing a plugin.

An action is added through `IMeerkatApp`, like everything a plugin adds to Meerkat (see
[Extending Meerkat](extending.md)). It is added once and asked about for every machine:

```csharp
app.Machines.Actions.Add(new MachineAction
{
    Id = "restart-service",
    Label = "Restart service …",
    SearchLabel = "Restart the service on a server",
    AppliesTo = machine => machine.IsOnline && IsSetUpFor(machine.Id),
    Confirm = (machine, _) => new WidgetActionConfirmation($"Restart the service on {machine.Name}?", "Everyone is signed out.", "Restart"),
    RunningText = (_, _) => "Restarting the service …",
    Run = (machine, _, cancellationToken) => RestartAsync(machine.Id, cancellationToken),
});
```

- `AppliesTo` is called on the UI thread, once per machine and often. Answer from what the plugin
  already knows; do not reach the machine there. Say no for a machine the plugin is not set up for.
  Without it the action is offered for every machine.
- `Run` shows its result with the machine: `Message`, and `Detail` below it. A failure stays until the
  user dismisses it. An exception is shown as a failure.
- For something that is chosen first, set `Chooser`: it loads the choices when the user picked the
  action, the card lists them, and `Confirm` and `Run` get the chosen one. Asked from the action search,
  the card is shown for it.
- Keep `Id` stable: the action search lists the action once and lets the user pick the machine. Adding
  the same `Id` again replaces the earlier action.
- For what a machine that does not answer needs, such as switching it on, set `ShowOnOfflineCard`: the
  card of such a machine then has a button with the `Label`, and menus list the action first. Offer it
  whether the machine answers or not; the widget that shows the machine decides when the button is of use.
- `Add` returns what takes the action back. A widget that adds actions in `StartAsync` disposes it in
  `StopAsync`, so that a widget that is switched off offers nothing. What a plugin without a widget adds
  in `Load` stays for as long as Meerkat runs.
- This needs the contracts 2.1. A Meerkat that brings 2.0 refuses a plugin built against 2.1.

A widget that shows machines itself can offer what plugins do for them: it calls
`app.Machines.ActionsFor(machine)` and listens to `app.Machines.Changed`. Each offer names whose it is
and holds the action as it is for that machine. It runs an action only when the user chose it, after
asking what its `Confirm` returns.

### The earlier way

The contracts 2.0 had these actions as a member of the widget, `IOverlayWidget.GetMachineActions`,
which only a widget could offer, and `IWidgetMachineActions` as the service that lists them. Both
still work and are marked as obsolete: what a widget returns from `GetMachineActions` is offered next
to what was added through `app.Machines`, and both lists answer the same. To move over, add a
`MachineAction` for each action instead: what `GetMachineActions` decided by returning it or not
becomes `AppliesTo`, `Title` becomes `Label`, `SearchTitle` becomes `SearchLabel`, and `Confirm`,
`RunningText`, `Run` and the `Load` of a chooser are handed the machine.

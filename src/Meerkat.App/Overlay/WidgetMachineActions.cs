using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;

namespace Meerkat.App.Overlay;

/// <summary>
/// Collects what is offered for a machine: the actions plugins added through their
/// <see cref="IMeerkatApp"/>, and what widgets still offer the earlier way. Widgets are created before
/// the shell is, so the shell says later which of them run; until then no widget is asked.
/// </summary>
#pragma warning disable CS0618 // The earlier way is kept working for plugins built against the contracts 2.0.
public sealed class WidgetMachineActions(ErrorLog errorLog) : IWidgetMachineActions
#pragma warning restore CS0618
{
    private readonly List<Added> _added = [];
    private Func<IEnumerable<IOverlayWidget>> _running = () => [];

    public event EventHandler? Changed;

    public void Attach(Func<IEnumerable<IOverlayWidget>> running) => _running = running;

    /// <summary>Adds an action of a plugin; what is returned takes it back.</summary>
    /// <param name="owner">The plugin the action belongs to.</param>
    public IDisposable Add(string owner, MachineAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var added = new Added(owner, action);
        var known = _added.FindIndex(other => other.Owner == owner && other.Action.Id == action.Id);
        if (known >= 0)
        {
            // A widget adds its actions whenever it starts; the second time must not make two of them.
            _added[known] = added;
        }
        else
        {
            _added.Add(added);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return new Withdrawal(() =>
        {
            if (_added.Remove(added))
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    /// <summary>What a plugin added, as lines for the settings: "Wake up" on machines.</summary>
    public IReadOnlyList<string> Describe(string owner) =>
        [.. _added.Where(added => added.Owner == owner).Select(added => $"\"{added.Action.Label}\" on machines")];

    public IReadOnlyList<WidgetMachineActionOffer> For(WidgetMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        var offers = new List<WidgetMachineActionOffer>();
        foreach (var widget in _running())
        {
            try
            {
#pragma warning disable CS0618 // The earlier way is kept working for plugins built against the contracts 2.0.
                offers.AddRange(widget.GetMachineActions(machine).Select(action => new WidgetMachineActionOffer(widget.Id, action)).ToList());
#pragma warning restore CS0618
            }
            catch (Exception exception)
            {
                // A widget that cannot say what it offers must not take the offers of the others with it.
                errorLog.Write($"Widget '{widget.Id}' failed to list its actions for a machine", exception);
            }
        }

        offers.AddRange(_added.Where(added => Applies(added, machine)).Select(added => new WidgetMachineActionOffer(added.Owner, Bind(added, machine))));
        return offers;
    }

    /// <summary>Raises <see cref="Changed"/>. Called whenever a widget reported a change, started or stopped.</summary>
    public void Refresh() => Changed?.Invoke(this, EventArgs.Empty);

    private bool Applies(Added added, WidgetMachine machine)
    {
        try
        {
            return added.Action.AppliesTo?.Invoke(machine) ?? true;
        }
        catch (Exception exception)
        {
            errorLog.Write($"Machine action '{added.Action.Id}' of '{added.Owner}' failed to say whether it applies", exception);
            return false;
        }
    }

    /// <summary>The action as whoever shows the machine sees it: with the machine it was listed for.</summary>
    private WidgetMachineAction Bind(Added added, WidgetMachine machine)
    {
        var action = added.Action;
        return new WidgetMachineAction
        {
            Id = action.Id,
            Title = action.Label,
            ShowOnOfflineCard = action.ShowOnOfflineCard,
            SearchTitle = action.SearchLabel,
            Chooser = action.Chooser is { } chooser
                ? new WidgetMachineChooser
                {
                    LoadingText = chooser.LoadingText,
                    ChooseText = chooser.ChooseText,
                    Load = cancellationToken => chooser.Load(machine, cancellationToken),
                }
                : null,
            Confirm = action.Confirm is { } confirm ? choice => confirm(machine, choice) : null,
            RunningText = action.RunningText is { } runningText ? choice => runningText(machine, choice) : null,
            Run = (choice, cancellationToken) => RunAsync(added, machine, choice, cancellationToken),
        };
    }

    private async Task<WidgetActionResult> RunAsync(Added added, WidgetMachine machine, WidgetMachineChoice? choice, CancellationToken cancellationToken)
    {
        try
        {
            return await added.Action.Run(machine, choice, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return WidgetActionResult.Failure("Cancelled.");
        }
        catch (Exception exception)
        {
            // What a plugin throws is its failure, not that of the widget the machine is shown in.
            errorLog.Write($"Machine action '{added.Action.Id}' of '{added.Owner}' failed", exception);
            return WidgetActionResult.Failure($"{added.Action.Label} failed", exception.Message);
        }
    }

    private sealed record Added(string Owner, MachineAction Action);

    private sealed class Withdrawal(Action withdraw) : IDisposable
    {
        public void Dispose() => withdraw();
    }
}

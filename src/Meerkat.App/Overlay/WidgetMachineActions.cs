using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;

namespace Meerkat.App.Overlay;

/// <summary>
/// Collects what the widgets offer for a machine. Widgets are created before the shell is, so the shell
/// says later which of them run; until then nothing is offered.
/// </summary>
public sealed class WidgetMachineActions(ErrorLog errorLog) : IWidgetMachineActions
{
    private Func<IEnumerable<IOverlayWidget>> _running = () => [];

    public event EventHandler? Changed;

    public void Attach(Func<IEnumerable<IOverlayWidget>> running) => _running = running;

    public IReadOnlyList<WidgetMachineActionOffer> For(WidgetMachine machine)
    {
        var offers = new List<WidgetMachineActionOffer>();
        foreach (var widget in _running())
        {
            try
            {
                offers.AddRange(widget.GetMachineActions(machine).Select(action => new WidgetMachineActionOffer(widget.Id, action)).ToList());
            }
            catch (Exception exception)
            {
                // A widget that cannot say what it offers must not take the offers of the others with it.
                errorLog.Write($"Widget '{widget.Id}' failed to list its actions for a machine", exception);
            }
        }

        return offers;
    }

    /// <summary>Raises <see cref="Changed"/>. Called whenever a widget reported a change, started or stopped.</summary>
    public void Refresh() => Changed?.Invoke(this, EventArgs.Empty);
}

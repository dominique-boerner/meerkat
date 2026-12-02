using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;

namespace Meerkat.App.Overlay;

/// <summary>A widget that is switched on and works, and whether the user allowed it to share.</summary>
public readonly record struct RunningWidget(IOverlayWidget Widget, bool IsShared);

/// <summary>
/// Hands the reports of the widgets to other widgets. Widgets are created before the shell is, so the
/// shell says later which of them run; until then there is nothing to read.
/// </summary>
public sealed class WidgetReports(ErrorLog errorLog) : IWidgetReports
{
    private Func<IEnumerable<RunningWidget>> _running = () => [];
    private string _offered = string.Empty;

    public event EventHandler? Changed;

    public void Attach(Func<IEnumerable<RunningWidget>> running) => _running = running;

    public IReadOnlyList<WidgetReportSource> All()
    {
        var sources = new List<WidgetReportSource>();
        foreach (var (widget, isShared) in _running())
        {
            try
            {
                // Without a word on what it shares a widget shares nothing, whatever it lists.
                if (widget.ReportsDescription is not { } description)
                {
                    continue;
                }

                // The switch is enforced here, not left to the widget: one that is not allowed is not even asked.
                sources.Add(new WidgetReportSource(widget.Id, widget.Title, description, isShared, isShared ? [.. widget.Reports] : []));
            }
            catch (Exception exception)
            {
                // A widget that cannot say what it knows must not keep the others from being read.
                errorLog.Write($"Widget '{widget.Id}' failed to list its reports", exception);
            }
        }

        return sources;
    }

    /// <summary>
    /// Raises <see cref="Changed"/> if something else is offered than the last time. Called whenever a
    /// widget reported a change, which is far more often than its reports change.
    /// </summary>
    public void Refresh()
    {
        var offered = string.Join('\n', All().Select(source =>
            $"{source.WidgetId}\t{source.IsShared}\t{string.Join('\t', source.Reports.Select(report => $"{report.Id}={report.Severity}"))}"));
        if (offered != _offered)
        {
            _offered = offered;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

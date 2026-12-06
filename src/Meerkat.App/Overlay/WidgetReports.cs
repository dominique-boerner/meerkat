using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;

namespace Meerkat.App.Overlay;

/// <summary>A widget that is switched on and works.</summary>
public readonly record struct RunningWidget(IOverlayWidget Widget);

/// <summary>
/// Hands the reports of the widgets to other widgets. Widgets are created before the shell is, so the
/// shell says later which of them run; until then there is nothing to read.
/// </summary>
public sealed class WidgetReports(ErrorLog errorLog)
{
    private Func<IEnumerable<RunningWidget>> _running = () => [];
    private string _offered = string.Empty;

    public event EventHandler? Changed;

    public void Attach(Func<IEnumerable<RunningWidget>> running) => _running = running;

    public IReadOnlyList<WidgetReportSource> All()
    {
        var sources = new List<WidgetReportSource>();
        foreach (var widget in _running().Select(running => running.Widget))
        {
            try
            {
                // Without a word on what it shares a widget shares nothing, whatever it lists.
                if (widget.ReportsDescription is not { } description)
                {
                    continue;
                }

                // What a widget describes and lists is what plugins may read; there is nothing to allow first.
                sources.Add(new WidgetReportSource(widget.Id, widget.Title, description, IsShared: true, [.. widget.Reports]));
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

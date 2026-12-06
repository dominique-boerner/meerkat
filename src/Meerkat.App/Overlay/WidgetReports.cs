using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;

namespace Meerkat.App.Overlay;

/// <summary>A widget that is switched on and works, and whether the user allowed it to share.</summary>
public readonly record struct RunningWidget(IOverlayWidget Widget, bool IsShared);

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
    /// One report of one widget, for an action the user chose on it. The switch of the user is about
    /// what is read without asking; choosing an action on a report is the asking, as it is for a note, so
    /// the report is found here whether the widget shares or not.
    /// </summary>
    public WidgetReportContext? Find(string widgetId, string reportId)
    {
        foreach (var (widget, _) in _running())
        {
            if (widget.Id != widgetId)
            {
                continue;
            }

            try
            {
                return widget.ReportsDescription is not null && widget.Reports.FirstOrDefault(report => report.Id == reportId) is { } report
                    ? new WidgetReportContext(widget.Id, widget.Title, report)
                    : null;
            }
            catch (Exception exception)
            {
                errorLog.Write($"Widget '{widget.Id}' failed to list its reports", exception);
                return null;
            }
        }

        return null;
    }

    /// <summary>Whether a report is still there, for what was said about it: shared or not.</summary>
    public bool Has(string widgetId, string reportId) => Find(widgetId, reportId) is not null;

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

    private IReadOnlyList<WidgetReport> Listed(IOverlayWidget widget)
    {
        try
        {
            return widget.ReportsDescription is null ? [] : [.. widget.Reports];
        }
        catch (Exception exception)
        {
            errorLog.Write($"Widget '{widget.Id}' failed to list its reports", exception);
            return [];
        }
    }
}

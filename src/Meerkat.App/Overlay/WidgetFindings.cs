using Meerkat.Abstractions;

namespace Meerkat.App.Overlay;

/// <summary>
/// Keeps what widgets found out about the reports of other widgets, and passes on the request to look
/// into one. It only knows the reports <see cref="WidgetReports"/> hands out, so the switch that decides
/// what may be read also decides what may be written on.
/// </summary>
public sealed class WidgetFindings : IWidgetFindings
{
    private readonly WidgetReports _reports;
    private readonly Dictionary<(string WidgetId, string ReportId), WidgetFinding> _findings = [];
    private readonly List<WidgetExplainer> _explainers = [];

    public WidgetFindings(WidgetReports reports)
    {
        _reports = reports;
        reports.Changed += OnReportsChanged;
    }

    public event EventHandler? Changed;

    public WidgetExplainer? Explainer => _explainers.LastOrDefault();

    public IDisposable Offer(WidgetExplainer explainer)
    {
        _explainers.Add(explainer);
        Changed?.Invoke(this, EventArgs.Empty);
        return new Withdrawal(() =>
        {
            if (_explainers.Remove(explainer))
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    public bool CanExplain(string widgetId, string reportId) => Explainer is not null && Find(widgetId, reportId) is not null;

    public async Task<WidgetFinding?> ExplainAsync(string widgetId, string reportId, CancellationToken cancellationToken)
    {
        if (Explainer is not { } explainer || Find(widgetId, reportId) is not var (source, report))
        {
            return null;
        }

        var finding = await explainer.Explain(source, report, cancellationToken);

        // Looking into it took time: the report may be gone by now, and SetFinding drops the finding then.
        SetFinding(widgetId, reportId, finding);
        return finding;
    }

    public WidgetFinding? FindingFor(string widgetId, string reportId) => _findings.GetValueOrDefault((widgetId, reportId));

    public void SetFinding(string widgetId, string reportId, WidgetFinding? finding)
    {
        if (finding is null)
        {
            if (_findings.Remove((widgetId, reportId)))
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        // Who may not read a report may not write on it either.
        if (Find(widgetId, reportId) is null)
        {
            return;
        }

        _findings[(widgetId, reportId)] = finding;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private (WidgetReportSource Source, WidgetReport Report)? Find(string widgetId, string reportId) =>
        _reports.All().FirstOrDefault(source => source.WidgetId == widgetId) is { } source
        && source.Reports.FirstOrDefault(report => report.Id == reportId) is { } report
            ? (source, report)
            : null;

    private void OnReportsChanged(object? sender, EventArgs e)
    {
        // A finding is about a report; once that is gone, or no longer shared, so is the finding.
        var there = _reports.All().SelectMany(source => source.Reports.Select(report => (source.WidgetId, report.Id))).ToHashSet();
        foreach (var key in _findings.Keys.Where(key => !there.Contains(key)).ToList())
        {
            _findings.Remove(key);
        }

        // Told in any case: whether a widget shares decides whether its reports can be asked about.
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Withdrawal(Action withdraw) : IDisposable
    {
        public void Dispose() => withdraw();
    }
}

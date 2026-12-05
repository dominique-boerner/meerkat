using Meerkat.Abstractions;
using Meerkat.App.Overlay;

namespace Meerkat.App.Edge;

/// <summary>
/// Tells which alerts are new. Without the status bar no card appears for them, so the shell announces them
/// as notifications of the desktop instead.
/// </summary>
internal sealed class AlertNews
{
    /// <summary>An alert that is gone and back within this time, as with a flaky connection, is not news.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(15);

    private const int MaxLines = 3;

    private readonly Dictionary<string, DateTimeOffset> _seen = [];

    /// <summary>
    /// Takes what the widgets report now and returns the alerts that would have brought a new card to the
    /// status bar: errors, and warnings that ask for it, that were not put away.
    /// </summary>
    public IReadOnlyList<WidgetAlert> Take(IEnumerable<WidgetSnapshot> reports, IReadOnlyDictionary<string, DateTimeOffset?> hidden, DateTimeOffset now)
    {
        foreach (var key in _seen.Where(entry => now - entry.Value >= Quiet).Select(entry => entry.Key).ToList())
        {
            _seen.Remove(key);
        }

        var news = new List<WidgetAlert>();
        foreach (var report in reports)
        {
            foreach (var alert in report.Alerts.Where(alert => alert.Severity == WidgetSeverity.Error || alert.Prominent))
            {
                var key = StatusBarViewModel.GetAlertKey(report.WidgetId, alert);

                // One that was only muted for a while is news again when that time is over, as its card is.
                if (hidden.ContainsKey(key))
                {
                    _seen.Remove(key);
                    continue;
                }

                if (!_seen.ContainsKey(key))
                {
                    news.Add(alert);
                }

                _seen[key] = now;
            }
        }

        return [.. news.OrderByDescending(alert => alert.Severity)];
    }

    /// <summary>One message for all that came at once.</summary>
    public static string Describe(IReadOnlyList<WidgetAlert> alerts)
    {
        var lines = alerts.Take(MaxLines)
            .Select(alert => alert.Detail.Length > 0 ? $"{alert.Title} – {alert.Detail}" : alert.Title)
            .ToList();
        if (alerts.Count > MaxLines)
        {
            lines.Add($"+{alerts.Count - MaxLines} more");
        }

        return string.Join('\n', lines);
    }
}

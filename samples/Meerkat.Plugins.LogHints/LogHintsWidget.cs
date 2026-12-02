using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Meerkat.Abstractions;

namespace Meerkat.Plugins.LogHints;

/// <summary>
/// Shows how one widget adds to what another one shows. It offers to look into the reports of other
/// widgets and answers with the lines that look like the reason; the widget the report belongs to
/// shows the answer on its own page. Whatever looks into a report, a search for words as here or a
/// service that is asked, hands its answer back the same way.
/// </summary>
public sealed class LogHintsWidget(IWidgetFindings findings) : IOverlayWidget
{
    /// <summary>What a line that names a reason tends to contain; the first ones say more than the last.</summary>
    private static readonly string[] Telling = ["exception", "refused", "denied", "not found", "timed out", "error", "failed", "exit code"];

    private const int MaxLines = 6;

    private TextBlock? _view;
    private IDisposable? _offer;

    public string Id => "sample-log-hints";

    public string Title => "Log hints";

    public string Icon => "";

    public FrameworkElement View => _view ??= new TextBlock
    {
        Text = "Adds a \"Why?\" button to what other widgets report, where you allowed them to share. It answers with the lines of the report that look like the reason.",
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(6),
    };

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // From now on the widgets that share show the button, and the shell calls ExplainAsync when it is pressed.
        _offer = findings.Offer(new WidgetExplainer("Why?", ExplainAsync));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _offer?.Dispose();
        _offer = null;
        return Task.CompletedTask;
    }

    private async Task<WidgetFinding?> ExplainAsync(WidgetReportSource source, WidgetReport report, CancellationToken cancellationToken)
    {
        var text = await report.Read(cancellationToken);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var hits = Find(lines);
        if (hits.Count == 0)
        {
            // Nothing to say; the widget that asked tells the user so.
            return null;
        }

        return new WidgetFinding
        {
            Title = "Lines that stand out",
            Text = hits.MinBy(hit => hit.Rank).Line.Text,
            Source = "Log hints",
            Evidence = [new WidgetFindingEvidence(report.Title, [.. hits.Select(hit => hit.Line)])],
            Actions =
            [
                new WidgetFindingAction
                {
                    Label = "Copy lines",
                    Run = () =>
                    {
                        Clipboard.SetText(string.Join(Environment.NewLine, hits.Select(hit => hit.Line.Text)));
                        return Task.CompletedTask;
                    },
                },
                new WidgetFindingAction
                {
                    Label = "Dismiss",
                    Run = () =>
                    {
                        findings.SetFinding(source.WidgetId, report.Id, null);
                        return Task.CompletedTask;
                    },
                },
            ],
            Note = $"Read {lines.Length} lines of what {source.WidgetTitle} reports. Nothing left this computer.",
        };
    }

    /// <summary>The lines that contain one of the words, word for word and with their number, so that they can be checked.</summary>
    public static IReadOnlyList<(WidgetFindingLine Line, int Rank)> Find(IReadOnlyList<string> lines) =>
    [
        .. lines
            .Select((line, index) => (
                Line: new WidgetFindingLine((index + 1).ToString(CultureInfo.InvariantCulture), line.Trim()),
                Rank: Array.FindIndex(Telling, word => line.Contains(word, StringComparison.OrdinalIgnoreCase))))
            .Where(hit => hit.Rank >= 0)
            .Take(MaxLines),
    ];
}

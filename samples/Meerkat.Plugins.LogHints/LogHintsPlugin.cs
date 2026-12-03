using System.Globalization;
using Meerkat.Abstractions;

namespace Meerkat.Plugins.LogHints;

/// <summary>
/// Shows how a plugin extends Meerkat without a widget of its own. It offers an action on what widgets
/// report and answers with the lines that look like the reason; the widget the report belongs to shows
/// the button and the answer on its own page. Whatever looks into a report, a search for words as here
/// or a service that is asked, hands its answer back the same way.
/// </summary>
public sealed class LogHintsPlugin : IMeerkatPlugin
{
    /// <summary>What a line that names a reason tends to contain; the first ones say more than the last.</summary>
    private static readonly string[] Telling = ["exception", "refused", "denied", "not found", "timed out", "error", "failed", "exit code"];

    private const int MaxLines = 6;

    public void Load(IMeerkatApp app) => app.Reports.Actions.Add(new Contribution<WidgetReportContext>
    {
        Id = "hints",
        Label = "Why?",

        // Offered where something went wrong; a report that only describes has no reason to look for.
        AppliesTo = context => context.Report.Severity != WidgetSeverity.Ok,
        Run = ExplainAsync,
    });

    private static async Task<WidgetActionResult> ExplainAsync(WidgetReportContext context, CancellationToken cancellationToken)
    {
        var text = await context.Report.Read(cancellationToken);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var hits = Find(lines);
        if (hits.Count == 0)
        {
            return WidgetActionResult.Success($"No line of what {context.WidgetTitle} reports stands out.");
        }

        // The message is the line that says most; the detail shows all of them with their numbers, so that they can be checked.
        return WidgetActionResult.Success(
            hits.MinBy(hit => hit.Rank).Text,
            string.Join(Environment.NewLine, hits.Select(hit => $"{hit.Number.ToString(CultureInfo.InvariantCulture),4}  {hit.Text}")));
    }

    /// <summary>The lines that contain one of the words, word for word and with their number.</summary>
    public static IReadOnlyList<(int Number, string Text, int Rank)> Find(IReadOnlyList<string> lines) =>
    [
        .. lines
            .Select((line, index) => (
                Number: index + 1,
                Text: line.Trim(),
                Rank: Array.FindIndex(Telling, word => line.Contains(word, StringComparison.OrdinalIgnoreCase))))
            .Where(hit => hit.Rank >= 0)
            .Take(MaxLines),
    ];
}

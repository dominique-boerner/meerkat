using Meerkat.Abstractions;
using Meerkat.App.Overlay;

namespace Meerkat.App.Edge;

/// <summary>What the dot on the button says, from what the status bar would show.</summary>
/// <param name="Severity"><see cref="WidgetSeverity.Ok"/> shows no dot.</param>
/// <param name="IsKnown">
/// Nothing is new: what is wrong was put away by the user. As with the chips of the bar, the dot is then only
/// an outline.
/// </param>
internal sealed record EdgeAttention(WidgetSeverity Severity, bool IsKnown = false)
{
    public static EdgeAttention None { get; } = new(WidgetSeverity.Ok);

    public static EdgeAttention From(StatusBarViewModel statusBar)
    {
        var news = statusBar.Alerts.Select(card => card.Severity)
            .Concat(statusBar.Chips.Where(chip => !chip.IsAcknowledged).Select(chip => chip.Severity))
            .Append(statusBar.MoreHintsCount is null ? WidgetSeverity.Ok : WidgetSeverity.Warning)
            .Max();
        if (news != WidgetSeverity.Ok)
        {
            return new EdgeAttention(news);
        }

        var known = statusBar.Chips.Select(chip => chip.Severity).Append(WidgetSeverity.Ok).Max();
        return known == WidgetSeverity.Ok ? None : new EdgeAttention(known, IsKnown: true);
    }
}

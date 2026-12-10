using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.Abstractions;

namespace Meerkat.App.Overlay;

/// <summary>
/// What one widget tells in the bar. A widget that reports more than one thing, as Docker does with its
/// containers and its images, is one source there: the bar says who has trouble, the panel says what.
/// </summary>
/// <param name="Key">Says which source this is from one update to the next.</param>
public sealed record BarSource(string Key, string Label, string Summary, WidgetSeverity Severity, bool IsAcknowledged = false, string? WidgetId = null);

/// <summary>Stands for the sources while the bar is folded and every one of them is fine.</summary>
/// <param name="Text">What the chip says beside its check mark: "All good".</param>
/// <param name="Description">What it stands for, for the tip and for a screen reader.</param>
public sealed record BarSummary(int Count, string Text, string Description);

/// <summary>The sources of the bar in the order they stand in, which of them show, and the chip for the rest.</summary>
public sealed record BarContent(IReadOnlyList<BarSource> Sources, IReadOnlyList<BarSource> Shown, BarSummary? Summary);

/// <summary>
/// Decides what the bar shows. A source that is fine has nothing to tell, so the folded bar names only
/// those that are not. While all are fine, one chip says so; it is gone as soon as one is not, so that
/// green and red never stand side by side.
/// </summary>
public static class BarChips
{
    /// <summary>What the folded bar says while every source is fine.</summary>
    public const string AllGood = "All good";

    /// <summary>
    /// Makes one source of what each widget reports. The first entry of a widget names it; a further one
    /// is added to its figure only while it has something to tell, and the gravest of them colours it.
    /// </summary>
    public static IReadOnlyList<BarSource> Merge(IReadOnlyList<StatusChipViewModel> chips)
    {
        var sources = new List<BarSource>();
        var known = new Dictionary<string, int>();
        var keys = new HashSet<string>();
        foreach (var chip in chips)
        {
            if (chip.WidgetId is { } widgetId && known.TryGetValue(widgetId, out var index))
            {
                var first = sources[index];
                sources[index] = first with
                {
                    Summary = chip.Severity == WidgetSeverity.Ok ? first.Summary : $"{first.Summary} · {chip.Label} {chip.Summary}",
                    Severity = (WidgetSeverity)Math.Max((int)first.Severity, (int)chip.Severity),
                    IsAcknowledged = first.IsAcknowledged || chip.IsAcknowledged,
                };
                continue;
            }

            if (chip.WidgetId is not null)
            {
                known[chip.WidgetId] = sources.Count;
            }

            // Two entries nobody speaks for may carry the same label; each is a source of its own all the same.
            var key = chip.WidgetId ?? chip.Label;
            while (!keys.Add(key))
            {
                key += "+";
            }

            sources.Add(new BarSource(key, chip.Label, chip.Summary, chip.Severity, chip.IsAcknowledged, chip.WidgetId));
        }

        return sources;
    }

    /// <param name="alwaysAll">The user wants the bar as it was: every source, in the order of the widgets.</param>
    /// <param name="isUnfolded">The pointer is on the bar, which shows every source for as long.</param>
    public static BarContent Arrange(IReadOnlyList<BarSource> sources, bool alwaysAll, bool isUnfolded)
    {
        if (alwaysAll)
        {
            return new BarContent(sources, sources, null);
        }

        // Errors first, then warnings. The order holds while the bar is unfolded as well, so that
        // unfolding only adds chips and moves none. OrderBy keeps the order of the widgets among equals.
        var ordered = sources.OrderBy(source => source.Severity switch
        {
            WidgetSeverity.Error => 0,
            WidgetSeverity.Warning => 1,
            _ => 2,
        }).ToList();
        if (isUnfolded)
        {
            return new BarContent(ordered, ordered, null);
        }

        var fine = ordered.Where(source => source.Severity == WidgetSeverity.Ok).ToList();
        var summary = fine.Count == 0 || fine.Count < ordered.Count
            ? null
            : new BarSummary(
                fine.Count,
                AllGood,
                $"{fine.Count} {(fine.Count == 1 ? "source" : "sources")} OK: {string.Join(", ", fine.Select(source => source.Label))}");
        return new BarContent(ordered, [.. ordered.Where(source => source.Severity != WidgetSeverity.Ok)], summary);
    }
}

/// <summary>A source as the bar draws it: it stays the same object while what it tells changes, so that it can move instead of jump.</summary>
public sealed partial class BarChipViewModel(string key) : ObservableObject
{
    [ObservableProperty]
    private string _label = string.Empty;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private WidgetSeverity _severity;

    [ObservableProperty]
    private bool _isAcknowledged;

    [ObservableProperty]
    private string? _widgetId;

    /// <summary>False for a source that is fine while the bar is folded: it is counted, not shown.</summary>
    [ObservableProperty]
    private bool _isShown;

    /// <summary>True from the moment the source turned to an error until it is none any more; its dot beats once then.</summary>
    [ObservableProperty]
    private bool _pulses;

    public string Key { get; } = key;
}

/// <summary>The chip of the folded bar that says that every source is fine.</summary>
public sealed partial class BarSummaryViewModel : ObservableObject
{
    [ObservableProperty]
    private string _text = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private bool _isShown;
}

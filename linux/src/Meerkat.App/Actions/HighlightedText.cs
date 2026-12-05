using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace Meerkat.App.Actions;

/// <summary>Shows a title with the letters the search matched in the accent colour.</summary>
public static class HighlightedText
{
    public static readonly AttachedProperty<IReadOnlyList<TextSegment>?> SegmentsProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, IReadOnlyList<TextSegment>?>("Segments", typeof(HighlightedText));

    static HighlightedText() => SegmentsProperty.Changed.AddClassHandler<TextBlock>(OnSegmentsChanged);

    public static IReadOnlyList<TextSegment>? GetSegments(TextBlock element) => element.GetValue(SegmentsProperty);

    public static void SetSegments(TextBlock element, IReadOnlyList<TextSegment>? value) => element.SetValue(SegmentsProperty, value);

    private static void OnSegmentsChanged(TextBlock textBlock, AvaloniaPropertyChangedEventArgs e)
    {
        var inlines = textBlock.Inlines ??= [];
        inlines.Clear();
        foreach (var segment in (IReadOnlyList<TextSegment>?)e.NewValue ?? [])
        {
            var run = new Run(segment.Text);
            if (segment.IsMatch)
            {
                run.Bind(TextElement.ForegroundProperty, run.GetResourceObservable("Overlay.Accent"));
            }

            inlines.Add(run);
        }
    }
}

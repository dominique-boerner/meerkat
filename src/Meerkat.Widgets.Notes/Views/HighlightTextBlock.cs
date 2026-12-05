using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Meerkat.Widgets.Notes.Views;

/// <summary>Shows a text and marks in it what was searched for, so a result says at a glance why it was found.</summary>
public sealed class HighlightTextBlock : TextBlock
{
    public static readonly StyledProperty<string?> SourceProperty = AvaloniaProperty.Register<HighlightTextBlock, string?>(nameof(Source));

    public static readonly StyledProperty<string?> TermProperty = AvaloniaProperty.Register<HighlightTextBlock, string?>(nameof(Term));

    /// <summary>The text to show.</summary>
    public string? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>What to mark in it, wherever it occurs and in whatever letter case.</summary>
    public string? Term
    {
        get => GetValue(TermProperty);
        set => SetValue(TermProperty, value);
    }

    // Styles for a TextBlock apply to this one as well.
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty || change.Property == TermProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        var text = Source ?? string.Empty;
        var term = Term?.Trim() ?? string.Empty;
        var inlines = Inlines ??= [];
        inlines.Clear();
        if (term.Length == 0)
        {
            inlines.Add(new Run(text));
            return;
        }

        var start = 0;
        for (var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(term, start, StringComparison.OrdinalIgnoreCase))
        {
            inlines.Add(new Run(text[start..at]));
            var found = new Run(text.Substring(at, term.Length)) { FontWeight = FontWeight.SemiBold };
            found.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Overlay.Accent"));
            inlines.Add(found);
            start = at + term.Length;
        }

        inlines.Add(new Run(text[start..]));
    }
}

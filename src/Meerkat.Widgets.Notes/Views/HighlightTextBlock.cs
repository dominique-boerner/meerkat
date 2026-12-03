using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Meerkat.Widgets.Notes.Views;

/// <summary>Shows a text and marks in it what was searched for, so a result says at a glance why it was found.</summary>
public sealed class HighlightTextBlock : TextBlock
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(string), typeof(HighlightTextBlock), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty TermProperty = DependencyProperty.Register(
        nameof(Term), typeof(string), typeof(HighlightTextBlock), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>The text to show.</summary>
    public string? Source
    {
        get => (string?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>What to mark in it, wherever it occurs and in whatever letter case.</summary>
    public string? Term
    {
        get => (string?)GetValue(TermProperty);
        set => SetValue(TermProperty, value);
    }

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) => ((HighlightTextBlock)sender).Rebuild();

    private void Rebuild()
    {
        var text = Source ?? string.Empty;
        var term = Term?.Trim() ?? string.Empty;
        Inlines.Clear();
        if (term.Length == 0)
        {
            Inlines.Add(new Run(text));
            return;
        }

        var accent = TryFindResource("Overlay.Accent") as Brush;
        var start = 0;
        for (var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(term, start, StringComparison.OrdinalIgnoreCase))
        {
            Inlines.Add(new Run(text[start..at]));
            var found = new Run(text.Substring(at, term.Length)) { FontWeight = FontWeights.SemiBold };
            if (accent is not null)
            {
                found.Foreground = accent;
            }

            Inlines.Add(found);
            start = at + term.Length;
        }

        Inlines.Add(new Run(text[start..]));
    }
}

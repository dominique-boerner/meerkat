using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Meerkat.Widgets.Notes.Markdown;

namespace Meerkat.Widgets.Notes.Views;

/// <summary>A text block that shows one line of Markdown with inline code, bold and italic text.</summary>
public sealed class MarkdownTextBlock : TextBlock
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownTextBlock, string?>(nameof(Markdown), string.Empty);

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    // Styled like any other text block.
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // Inline code is sized relative to the text around it, which may be inherited only later.
        if (change.Property == MarkdownProperty || change.Property == FontSizeProperty)
        {
            Render();
        }
    }

    private void Render()
    {
        Inlines ??= [];
        Inlines.Clear();
        foreach (var run in MarkdownInline.Parse(Markdown ?? string.Empty))
        {
            var inline = new Run(run.Text);
            if (run.Style.HasFlag(InlineStyle.Bold))
            {
                inline.FontWeight = FontWeight.SemiBold;
            }

            if (run.Style.HasFlag(InlineStyle.Italic))
            {
                inline.FontStyle = FontStyle.Italic;
            }

            if (run.Style.HasFlag(InlineStyle.Code))
            {
                inline.Bind(TextElement.FontFamilyProperty, new DynamicResourceExtension("Overlay.MonoFont"));
                inline.Bind(TextElement.BackgroundProperty, new DynamicResourceExtension("Overlay.SurfaceRaised"));
                inline.FontSize = FontSize * 0.92;
            }

            Inlines.Add(inline);
        }
    }
}

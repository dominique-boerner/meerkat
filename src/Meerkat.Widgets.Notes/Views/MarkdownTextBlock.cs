using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Meerkat.Widgets.Notes.Markdown;

namespace Meerkat.Widgets.Notes.Views;

/// <summary>A link in a line was clicked.</summary>
public sealed class LinkActivatedEventArgs(RoutedEvent routedEvent, NoteLink link) : RoutedEventArgs(routedEvent)
{
    public NoteLink Link { get; } = link;
}

/// <summary>
/// A text block that shows one line of Markdown with inline code, bold and italic text, and with links
/// to notes and to websites that can be clicked.
/// </summary>
public sealed class MarkdownTextBlock : TextBlock
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownTextBlock, string?>(nameof(Markdown), string.Empty);

    /// <summary>
    /// The notes a link can lead to. Set once on the page and inherited by every line on it, so that
    /// all of them show anew which links lead somewhere when a note comes or goes.
    /// </summary>
    public static readonly AttachedProperty<NoteLinks?> LinksProperty =
        AvaloniaProperty.RegisterAttached<MarkdownTextBlock, Control, NoteLinks?>("Links", inherits: true);

    /// <summary>Raised when a link was clicked, and passed up to the page that knows where it leads.</summary>
    public static readonly RoutedEvent<LinkActivatedEventArgs> LinkActivatedEvent =
        RoutedEvent.Register<MarkdownTextBlock, LinkActivatedEventArgs>(nameof(LinkActivated), RoutingStrategies.Bubble);

    private const string NoteIcon = "\uE8A5";
    private const string LeavesIcon = "\uE8A7";

    // A space that keeps an icon on the line of the word it belongs to.
    private const string Glue = "\u00A0";

    // Where the links are in the text that is shown, counted in characters.
    private readonly List<(int Start, int End, NoteLink Link)> _links = [];
    private NoteLink? _pressed;
    private NoteLink? _hovered;

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    public event EventHandler<LinkActivatedEventArgs> LinkActivated
    {
        add => AddHandler(LinkActivatedEvent, value);
        remove => RemoveHandler(LinkActivatedEvent, value);
    }

    /// <summary>The links of the line in the order they are shown.</summary>
    public IReadOnlyList<NoteLink> ShownLinks => [.. _links.Select(link => link.Link)];

    public static NoteLinks? GetLinks(Control control) => control.GetValue(LinksProperty);

    public static void SetLinks(Control control, NoteLinks? value) => control.SetValue(LinksProperty, value);

    /// <summary>The link at a place of the text block; null where there is none.</summary>
    public NoteLink? LinkAt(Point point)
    {
        if (_links.Count == 0)
        {
            return null;
        }

        var hit = TextLayout.HitTestPoint(new Point(point.X - Padding.Left, point.Y - Padding.Top));
        if (!hit.IsInside)
        {
            return null;
        }

        foreach (var (start, end, link) in _links)
        {
            if (hit.TextPosition >= start && hit.TextPosition < end)
            {
                return link;
            }
        }

        return null;
    }

    // Styled like any other text block.
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // Inline code is sized relative to the text around it, which may be inherited only later.
        if (change.Property == MarkdownProperty
            || change.Property == FontSizeProperty
            || (change.Property == LinksProperty && _links.Exists(link => link.Link.Kind == LinkKind.Note)))
        {
            Render();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Hover(LinkAt(e.GetPosition(this)));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hover(null);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _pressed = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? LinkAt(e.GetPosition(this)) : null;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var pressed = _pressed;
        _pressed = null;

        // Handled, so that the click follows the link and does not open the block to be edited as well.
        if (pressed is not null && e.InitialPressMouseButton == MouseButton.Left && LinkAt(e.GetPosition(this)) == pressed)
        {
            e.Handled = true;
            RaiseEvent(new LinkActivatedEventArgs(LinkActivatedEvent, pressed));
        }
    }

    private void Hover(NoteLink? link)
    {
        if (link == _hovered)
        {
            return;
        }

        _hovered = link;
        if (link is null)
        {
            ClearValue(CursorProperty);
            ClearValue(ToolTip.TipProperty);
            return;
        }

        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, link.Kind == LinkKind.Web
            ? $"{link.Target}\nOpens in your browser"
            : GetLinks(this) is { } links && links.Resolve(link.Target) is { } note
                ? links.Preview(link.Target) is { } preview ? Preview(preview) : note
                : $"{link.Target}\nNot there yet. A click creates the note.");
    }

    // How the note begins that a link leads to, so that it need not be opened to know what it is.
    private static StackPanel Preview(NotePreview note)
    {
        var panel = new StackPanel { MaxWidth = 340, Spacing = 2 };
        panel.Children.Add(new TextBlock { Text = note.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (note.Folder.Length > 0)
        {
            panel.Children.Add(Muted(note.Folder.Replace(Storage.NotePath.Separator.ToString(), " › ", StringComparison.Ordinal)));
        }

        var text = note.Text.Length > 0
            ? new TextBlock { Text = note.Text, TextWrapping = TextWrapping.Wrap }
            : Muted("Nothing written yet");
        text.Margin = new Thickness(0, 6, 0, 6);
        panel.Children.Add(text);
        panel.Children.Add(Muted("Click to open"));
        return panel;
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        block.Bind(ForegroundProperty, new DynamicResourceExtension("Overlay.TextMuted"));
        return block;
    }

    private void Render()
    {
        Inlines ??= [];
        Inlines.Clear();
        _links.Clear();
        var links = GetLinks(this);
        var position = 0;
        foreach (var run in MarkdownInline.Parse(Markdown ?? string.Empty))
        {
            var start = position;
            var isMissing = run.Link is { Kind: LinkKind.Note } note && links?.Exists(note) != true;
            var colour = isMissing ? "Overlay.TextMuted" : "Overlay.Accent";
            if (run.Link is { Kind: LinkKind.Note })
            {
                position += Add(Icon(NoteIcon + Glue, colour));
            }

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

            if (run.Link is not null)
            {
                inline.Bind(TextElement.ForegroundProperty, new DynamicResourceExtension(colour));

                // A note that is not there yet is told apart by more than its colour.
                inline.TextDecorations = isMissing
                    ? [new TextDecoration { Location = TextDecorationLocation.Underline, StrokeDashArray = new AvaloniaList<double> { 2, 2 } }]
                    : Avalonia.Media.TextDecorations.Underline;
            }

            position += Add(inline);
            if (run.Link is { Kind: LinkKind.Web })
            {
                position += Add(Icon(Glue + LeavesIcon, colour));
            }

            if (run.Link is not null)
            {
                _links.Add((start, position, run.Link));
            }
        }
    }

    private int Add(Run run)
    {
        Inlines!.Add(run);
        return run.Text?.Length ?? 0;
    }

    // What says what kind of link it is: a note before its title, an arrow after what leaves Meerkat.
    private Run Icon(string text, string colour)
    {
        var icon = new Run(text) { FontSize = FontSize * 0.8 };
        icon.Bind(TextElement.FontFamilyProperty, new DynamicResourceExtension("Overlay.IconFont"));
        icon.Bind(TextElement.ForegroundProperty, new DynamicResourceExtension(colour));
        return icon;
    }
}

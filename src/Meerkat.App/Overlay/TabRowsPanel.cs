using Avalonia;
using Avalonia.Controls;

namespace Meerkat.App.Overlay;

/// <summary>
/// Lays out the tabs in the head of the panel in as many rows as they need. The first row is the one the
/// status bar had: it ends before the buttons of the head, and the others are below it, or above it in a
/// panel that grows up.
/// </summary>
public sealed class TabRowsPanel : Panel
{
    private const double RowSpacing = 4;

    public static readonly StyledProperty<double> FirstRowEndProperty =
        AvaloniaProperty.Register<TabRowsPanel, double>(nameof(FirstRowEnd));

    public static readonly StyledProperty<bool> UpwardsProperty =
        AvaloniaProperty.Register<TabRowsPanel, bool>(nameof(Upwards));

    private readonly Dictionary<Control, Place> _places = [];

    static TabRowsPanel()
    {
        AffectsMeasure<TabRowsPanel>(FirstRowEndProperty);
        AffectsArrange<TabRowsPanel>(UpwardsProperty);
    }

    /// <summary>The room the first row leaves free at its end.</summary>
    public double FirstRowEnd
    {
        get => GetValue(FirstRowEndProperty);
        set => SetValue(FirstRowEndProperty, value);
    }

    /// <summary>Whether further rows go above the first one instead of below it.</summary>
    public bool Upwards
    {
        get => GetValue(UpwardsProperty);
        set => SetValue(UpwardsProperty, value);
    }

    public int RowCount { get; private set; } = 1;

    public double RowHeight { get; private set; }

    /// <summary>The height of all rows, also while the panel is too small to show them.</summary>
    public double NeededHeight => (RowCount * RowHeight) + ((RowCount - 1) * RowSpacing);

    /// <summary>How far a tab is from where it would be if all tabs were in one row, as they are in the status bar.</summary>
    public Vector ToSingleRow(Control tab) => _places.TryGetValue(tab, out var place)
        ? new Vector(place.SingleRowX - place.X, (Upwards ? 1 : -1) * place.Row * (RowHeight + RowSpacing))
        : default;

    protected override Size MeasureOverride(Size availableSize)
    {
        RowHeight = 0;
        foreach (var child in Children)
        {
            child.Measure(Size.Infinity);
            RowHeight = Math.Max(RowHeight, child.DesiredSize.Height);
        }

        _places.Clear();
        double x = 0, singleRowX = 0, widest = 0;
        var row = 0;
        for (var index = 0; index < Children.Count; index++)
        {
            var child = Children[index];
            var width = child.DesiredSize.Width;
            var isSeparator = child.DataContext is TabSeparator;

            // The line between the two kinds of tabs stays with the tab that follows it.
            var needed = isSeparator && index + 1 < Children.Count ? width + Children[index + 1].DesiredSize.Width : width;
            var room = row == 0 ? availableSize.Width - FirstRowEnd : availableSize.Width;

            // A tab too wide for what the first row leaves goes to the next one, even if it would be the only one.
            if (x + needed > room && (x > 0 || row == 0))
            {
                row++;
                x = 0;
            }

            // At the start of a row there is nothing to set apart: the break does that.
            var taken = isSeparator && x == 0 ? 0 : width;
            _places[child] = new Place(row, x, taken, singleRowX);
            x += taken;
            singleRowX += width;
            widest = Math.Max(widest, x);
        }

        RowCount = row + 1;
        return new Size(widest, NeededHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            if (!_places.TryGetValue(child, out var place))
            {
                continue;
            }

            // A single row takes all the height there is. Of several, the first one stays at the edge of the
            // head the status bar was at, which is all that shows while the panel is still as small as the bar.
            var height = RowCount == 1 ? Math.Max(finalSize.Height, child.DesiredSize.Height) : RowHeight;
            var y = place.Row * (height + RowSpacing);
            if (Upwards && RowCount > 1)
            {
                y = finalSize.Height - height - y;
            }

            child.Arrange(new Rect(place.X, y, place.Width, height));
        }

        return finalSize;
    }

    private readonly record struct Place(int Row, double X, double Width, double SingleRowX);
}

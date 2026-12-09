using Avalonia;

namespace Meerkat.App.Overlay;

/// <summary>To which side of the status bar the panel grows.</summary>
public enum PanelGrowth
{
    /// <summary>The bar is on the left, so the panel keeps its left edge and grows to the right.</summary>
    Right,

    /// <summary>The bar is on the right, so the panel keeps its right edge and grows to the left.</summary>
    Left,

    /// <summary>The bar is in the middle, so the panel grows to both sides alike.</summary>
    BothSides,
}

/// <summary>
/// Where the panel is once the status bar has grown into it. The panel starts as the bar and grows away
/// from it towards the middle of the screen, so its head with the tabs stays where the bar was: at the
/// top of a panel that grows down, at the bottom of one that grows up. Everything is in units, relative
/// to the working area.
/// </summary>
/// <param name="Bar">The bar the panel grows out of and shrinks back into.</param>
/// <param name="Panel">The panel when it is open.</param>
/// <param name="GrowsUp">The bar is in the lower half, so the panel grows up and its head is at the bottom.</param>
public sealed record PanelPlacement(Rect Bar, Rect Panel, PanelGrowth Growth, bool GrowsUp)
{
    /// <summary>How far the panel swings beyond its size while it opens, as a part of the way it grows.</summary>
    public const double Overshoot = 0.035;

    // A bar whose middle is this close to the middle of the screen, as a part of its width, counts as centred.
    private const double CentreBand = 0.1;

    /// <summary>The working area the panel was placed in; the window does not reach beyond it.</summary>
    public Size? Area { get; init; }

    /// <summary>
    /// The window that holds the panel: with room around it for the swing, and reaching to the bar. The
    /// room ends at the working area. A panel nearly as wide as the screen would otherwise ask for a
    /// window wider than the screen, which Windows does not give: it makes the window as wide as it
    /// allows, and the panel in it is cut off at that edge. What the swing loses is beyond the screen.
    /// </summary>
    public Rect Window
    {
        get
        {
            var room = Math.Ceiling(Overshoot * Math.Max(Panel.Width - Bar.Width, Panel.Height - Bar.Height)) + 1;
            var window = Panel.Inflate(Math.Max(1, room));
            if (Area is { } area)
            {
                window = window.Intersect(new Rect(area));
            }

            return window.Union(Panel).Union(Bar);
        }
    }

    /// <summary>
    /// The width the panel is given for the page that is shown: the general width, or what the page needs
    /// when that is more. A width that is no number is ignored.
    /// </summary>
    public static double WantedWidth(double general, double? needed) =>
        needed is { } value && double.IsFinite(value) ? Math.Max(general, value) : general;

    /// <summary>
    /// The general width after the corner of the panel was dragged. On a page that needs more than the
    /// general width the panel is as wide as the page needs, and the drag starts from there: taken as it
    /// is, any drag would make every other page that wide as well. So there the general width only
    /// follows a drag beyond what the page needs, which is the user asking for more.
    /// </summary>
    public static double GeneralWidthAfterDrag(double general, double? needed, double dragged) =>
        needed is { } value && double.IsFinite(value) && value > general && dragged <= value ? general : dragged;

    /// <param name="x">The position of the bar, see <see cref="StatusBarPlacement"/>.</param>
    /// <param name="area">The size of the working area.</param>
    /// <param name="bar">The size of the bar.</param>
    /// <param name="wanted">The size the user gave the panel.</param>
    /// <param name="minimumHeight">Below this the pages no longer fit; the panel leaves the bar rather than be lower.</param>
    public static PanelPlacement Compute(double x, double y, Size area, Size bar, Size wanted, double minimumHeight) =>
        Compute(new Rect(ScreenGeometry.BarTopLeft(x, y, area, bar), bar), area, wanted, minimumHeight);

    /// <summary>The panel for a bar that is where it is, such as the icon of Meerkat in the menu bar of macOS.</summary>
    /// <param name="barRect">Where the panel grows out of, in units relative to the working area.</param>
    public static PanelPlacement Compute(Rect barRect, Size area, Size wanted, double minimumHeight)
    {
        var bar = barRect.Size;
        var centre = barRect.Center;

        var width = Math.Min(Math.Max(wanted.Width, bar.Width), Math.Max(bar.Width, area.Width - (2 * StatusBarPlacement.HorizontalEdge)));
        var growth = Math.Abs(centre.X - (area.Width / 2)) <= area.Width * CentreBand
            ? PanelGrowth.BothSides
            : centre.X > area.Width / 2 ? PanelGrowth.Left : PanelGrowth.Right;
        var left = growth switch
        {
            PanelGrowth.Left => barRect.Right - width,
            PanelGrowth.Right => barRect.X,
            _ => centre.X - (width / 2),
        };
        left = Clamp(left, StatusBarPlacement.HorizontalEdge, area.Width - StatusBarPlacement.HorizontalEdge - width);

        // Towards the half with more room; a bar at the top grows down, one at the bottom up.
        var growsUp = centre.Y > area.Height / 2;
        var room = growsUp ? barRect.Bottom - StatusBarPlacement.VerticalEdge : area.Height - StatusBarPlacement.VerticalEdge - barRect.Y;
        var most = Math.Max(bar.Height, area.Height - (2 * StatusBarPlacement.VerticalEdge));
        var height = Math.Min(Math.Min(wanted.Height, most), Math.Max(room, Math.Min(minimumHeight, most)));
        var top = Clamp(growsUp ? barRect.Bottom - height : barRect.Y, StatusBarPlacement.VerticalEdge, area.Height - StatusBarPlacement.VerticalEdge - height);

        return new PanelPlacement(barRect, new Rect(left, top, width, height), growth, growsUp) { Area = area };
    }

    // The lower limit wins where the area is too small for both.
    private static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(value, maximum));
}

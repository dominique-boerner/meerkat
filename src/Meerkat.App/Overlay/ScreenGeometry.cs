using Avalonia;

namespace Meerkat.App.Overlay;

/// <summary>
/// Turns the places Meerkat thinks in, device independent units within a monitor, into pixels of the screen
/// and back. Positions of windows are in pixels, their sizes in units; with fractional scaling the two must not
/// be mixed up.
/// </summary>
public static class ScreenGeometry
{
    /// <summary>The size of a working area given in pixels, in units.</summary>
    public static Size ToUnits(PixelRect area, double scaling) => new(area.Width / scaling, area.Height / scaling);

    /// <summary>
    /// Where the window of the status bar belongs. The window is only as large as the bar and its cards, and the
    /// bar lies at the edge of it that faces the nearer edge of the screen.
    /// </summary>
    /// <param name="window">The size of the window in units.</param>
    /// <param name="bar">The size of the bar alone in units.</param>
    public static PixelPoint PlaceStatusBar(double x, double y, PixelRect workingArea, double scaling, Size window, Size bar, EdgeGap gap)
    {
        var area = ToUnits(workingArea, scaling);
        var placement = StatusBarPlacement.Compute(x, y, area, bar, gap);
        var left = placement.GrowsLeft ? area.Width - placement.Margin.Right - window.Width : placement.Margin.Left;
        var top = placement.GrowsUp ? area.Height - placement.Margin.Bottom - window.Height : placement.Margin.Top;
        return new PixelPoint(
            workingArea.X + (int)Math.Round(left * scaling),
            workingArea.Y + (int)Math.Round(top * scaling));
    }

    /// <summary>The top left corner of the bar itself, in units relative to the working area.</summary>
    public static Point BarTopLeft(double x, double y, Size area, Size bar, EdgeGap gap)
    {
        var placement = StatusBarPlacement.Compute(x, y, area, bar, gap);
        return new Point(
            placement.GrowsLeft ? area.Width - placement.Margin.Right - bar.Width : placement.Margin.Left,
            placement.GrowsUp ? area.Height - placement.Margin.Bottom - bar.Height : placement.Margin.Top);
    }

    /// <summary>A rectangle given in units relative to a working area, in pixels of the screen.</summary>
    public static PixelRect ToPixels(Rect rectangle, PixelRect workingArea, double scaling) => new(
        workingArea.X + (int)Math.Round(rectangle.X * scaling),
        workingArea.Y + (int)Math.Round(rectangle.Y * scaling),
        (int)Math.Round(rectangle.Width * scaling),
        (int)Math.Round(rectangle.Height * scaling));

    /// <summary>
    /// A size in units that comes out as exactly this many pixels, also though Avalonia cuts off the fraction.
    /// </summary>
    public static double ExactUnits(int pixels, double scaling) => (pixels + 0.01) / scaling;
}

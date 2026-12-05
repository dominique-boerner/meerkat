using Avalonia;
using Meerkat.App.Overlay;

namespace Meerkat.App.Edge;

/// <summary>Where the strip and the button at the screen edge belong, in pixels of the X screen.</summary>
internal static class EdgeGeometry
{
    /// <summary>Thin, as it takes the pointer away from what lies below, such as the scroll bar of a window.</summary>
    public const int StripWidth = 2;

    /// <summary>The size of the button in units.</summary>
    public const double ButtonSize = 40;

    // The corners stay free: a click into the top right one closes a maximised window, and the lower one
    // often belongs to the panel of the desktop. In units.
    private const double TopMargin = 48;
    private const double BottomMargin = 48;

    /// <summary>
    /// The monitor at the right outer edge of the whole desktop. Of several ending there, as when they are
    /// stacked, the one the user chose for Meerkat, else the primary one, else the topmost.
    /// </summary>
    public static ScreenInfo Outermost(IReadOnlyList<ScreenInfo> monitors, string? preferred)
    {
        if (monitors.Count == 0)
        {
            return MonitorLocator.Resolve(monitors, preferred);
        }

        var edge = monitors.Max(monitor => monitor.Bounds.Right);
        return monitors
            .Where(monitor => monitor.Bounds.Right == edge)
            .OrderByDescending(monitor => preferred is not null && monitor.Name == preferred)
            .ThenByDescending(monitor => monitor.IsPrimary)
            .ThenBy(monitor => monitor.Bounds.Y)
            .First();
    }

    /// <summary>
    /// The strip lies at the very edge of the monitor, where the pointer comes to rest when pushed to the
    /// right, but only as high as what the panels of the desktop leave free.
    /// </summary>
    public static PixelRect Strip(ScreenInfo monitor)
    {
        var area = monitor.WorkingArea;
        var top = (int)Math.Round(TopMargin * monitor.Scaling);
        var height = area.Height - top - (int)Math.Round(BottomMargin * monitor.Scaling);
        if (height < ButtonSize * monitor.Scaling)
        {
            (top, height) = (0, area.Height);
        }

        return new PixelRect(monitor.Bounds.Right - StripWidth, area.Y + top, StripWidth, height);
    }

    /// <summary>
    /// The button stands beside the strip, level with the pointer and within the height of the strip. Beside,
    /// not under the pointer: opening the panel takes a movement onto it, so a pointer parked at the edge
    /// opens nothing.
    /// </summary>
    public static PixelRect Button(PixelRect strip, double scaling, int pointer)
    {
        var size = (int)Math.Round(ButtonSize * scaling);
        var top = Math.Clamp(pointer - (size / 2), strip.Y, Math.Max(strip.Y, strip.Bottom - size));
        return new PixelRect(strip.X - size, top, size, size);
    }
}

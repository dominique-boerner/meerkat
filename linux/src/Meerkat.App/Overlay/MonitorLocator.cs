using Avalonia;
using Avalonia.Controls;
using Meerkat.App.SettingsUi;

namespace Meerkat.App.Overlay;

/// <summary>A monitor as the X server reports it.</summary>
/// <param name="Name">The name of the output, such as "DP-1"; it stays the same across sessions.</param>
public sealed record ScreenInfo(string? Name, PixelRect Bounds, PixelRect WorkingArea, double Scaling, bool IsPrimary);

public static class MonitorLocator
{
    private static readonly ScreenInfo Fallback = new(null, new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1080), 1, IsPrimary: true);

    public static IReadOnlyList<ScreenInfo> From(Screens screens) =>
        [.. screens.All.Select(screen => new ScreenInfo(screen.DisplayName, screen.Bounds, screen.WorkingArea, screen.Scaling, screen.IsPrimary))];

    /// <summary>The monitor of that name; the primary one when it is gone.</summary>
    public static ScreenInfo Resolve(IReadOnlyList<ScreenInfo> monitors, string? name) =>
        (name is null ? null : monitors.FirstOrDefault(monitor => monitor.Name == name))
        ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary)
        ?? monitors.FirstOrDefault()
        ?? Fallback;

    /// <summary>The monitor a point lies on; the primary one if it lies on none or is not known.</summary>
    public static ScreenInfo At(IReadOnlyList<ScreenInfo> monitors, PixelPoint? point) =>
        (point is { } at ? monitors.FirstOrDefault(monitor => monitor.Bounds.Contains(at)) : null)
        ?? Resolve(monitors, null);

    public static IReadOnlyList<MonitorOption> GetOptions(IReadOnlyList<ScreenInfo> monitors)
    {
        var options = new List<MonitorOption> { new(null, "Primary monitor") };
        options.AddRange(monitors
            .Where(monitor => monitor.Name is not null)
            .OrderBy(monitor => monitor.Name, StringComparer.OrdinalIgnoreCase)
            .Select(monitor => new MonitorOption(monitor.Name, Describe(monitor))));
        return options;
    }

    // The size the desktop works with; under XWayland the pixels of the X server are not those of the monitor.
    private static string Describe(ScreenInfo monitor) =>
        $"{monitor.Name} – {Math.Round(monitor.Bounds.Width / monitor.Scaling)} × {Math.Round(monitor.Bounds.Height / monitor.Scaling)}"
        + (monitor.IsPrimary ? " (primary)" : string.Empty);
}

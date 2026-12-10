using Avalonia;
using Avalonia.Controls;
using Meerkat.App.SettingsUi;
using Meerkat.Platform;

namespace Meerkat.App.Overlay;

/// <summary>A monitor as the system reports it.</summary>
/// <param name="Name">What the monitor is known by in the settings.</param>
/// <param name="Model">What the monitor calls itself, where that is known and is not already its name.</param>
public sealed record ScreenInfo(string? Name, PixelRect Bounds, PixelRect WorkingArea, double Scaling, bool IsPrimary, string? Model = null);

public static class MonitorLocator
{
    private static readonly ScreenInfo Fallback = new(null, new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1080), 1, IsPrimary: true);

    /// <summary>
    /// The monitors, under the names the system has for them. Where it has none, a monitor goes by what
    /// it calls itself, which two of the same model share.
    /// </summary>
    public static IReadOnlyList<ScreenInfo> From(Screens screens, IMonitorNames names) =>
        [.. screens.All.Select(screen =>
        {
            var bounds = screen.Bounds;
            return names.NameAt(new PixelRectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height)) is { } name
                ? new ScreenInfo(name, bounds, screen.WorkingArea, screen.Scaling, screen.IsPrimary, screen.DisplayName)
                : new ScreenInfo(screen.DisplayName, bounds, screen.WorkingArea, screen.Scaling, screen.IsPrimary);
        })];

    /// <summary>The monitor of that name; the primary one when it is gone.</summary>
    public static ScreenInfo Resolve(IReadOnlyList<ScreenInfo> monitors, string? name) =>
        (name is null ? null : monitors.FirstOrDefault(monitor => monitor.Name == name))
        ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary)
        ?? monitors.FirstOrDefault()
        ?? Fallback;

    /// <summary>The monitor a point lies on; the one of that name if it lies on none or is not known.</summary>
    public static ScreenInfo At(IReadOnlyList<ScreenInfo> monitors, PixelPoint? point, string? name) =>
        (point is { } at ? monitors.FirstOrDefault(monitor => monitor.Bounds.Contains(at)) : null)
        ?? Resolve(monitors, name);

    /// <summary>
    /// The monitor the bar was dragged onto, given the working area it is on now; null when that is the
    /// monitor of that name, as before. A monitor the system has no name for cannot be chosen, unless
    /// it is the primary one, which is what no name means.
    /// </summary>
    public static ScreenInfo? DraggedTo(IReadOnlyList<ScreenInfo> monitors, PixelRect? workingArea, string? name)
    {
        var now = workingArea is { } area ? monitors.FirstOrDefault(monitor => monitor.WorkingArea == area) : null;
        return now is null || now == Resolve(monitors, name) || (now.Name is null && !now.IsPrimary) ? null : now;
    }

    public static IReadOnlyList<MonitorOption> GetOptions(IReadOnlyList<ScreenInfo> monitors)
    {
        var options = new List<MonitorOption> { new(null, "Primary monitor") };
        options.AddRange(monitors
            .Where(monitor => monitor.Name is not null)
            .OrderBy(monitor => monitor.Name, StringComparer.OrdinalIgnoreCase)
            .Select(monitor => new MonitorOption(monitor.Name, Describe(monitor))));
        return options;
    }

    // The size the desktop works with, which is not that of the monitor where it is scaled.
    private static string Describe(ScreenInfo monitor) =>
        $"{Label(monitor)} – {Math.Round(monitor.Bounds.Width / monitor.Scaling)} × {Math.Round(monitor.Bounds.Height / monitor.Scaling)}"
        + (monitor.IsPrimary ? " (primary)" : string.Empty);

    // The name of the system is that of an output, of which the number is all that says something. It is
    // what tells two monitors of the same model apart.
    private static string Label(ScreenInfo monitor)
    {
        var name = monitor.Name ?? string.Empty;
        if (monitor.Model is not { Length: > 0 } model)
        {
            return name;
        }

        var number = new string([.. name.Where(char.IsAsciiDigit)]);
        return $"{(number.Length > 0 ? number : name)} · {model}";
    }
}

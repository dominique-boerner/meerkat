using Avalonia;
using Avalonia.Controls;

namespace Meerkat.App.Interop;

/// <summary>How a window of Meerkat is to be treated by the window manager.</summary>
public enum OverlayWindowKind
{
    /// <summary>Stays on top, never takes the keyboard, shows in no list of windows and on every virtual desktop.</summary>
    StatusBar,

    /// <summary>Stays on top and shows in no list of windows, but takes the keyboard like any window.</summary>
    Panel,
}

/// <summary>What Avalonia has no API for and X11 needs to be asked directly.</summary>
public interface IWindowSystem
{
    /// <summary>
    /// To be called before every showing and once more right after it: the window manager forgets most of
    /// what it was told about a window when that window is hidden.
    /// </summary>
    void Configure(Window window, OverlayWindowKind kind);

    /// <summary>Brings a window to the user and gives it the keyboard, also when Meerkat was in the background.</summary>
    void Activate(Window window);

    /// <summary>Where the pointer is on the screen, in pixels; null if that cannot be told.</summary>
    PixelPoint? GetPointerPosition();

    /// <summary>
    /// Limits where a window takes the pointer to these rectangles, in pixels of the window; everywhere else
    /// clicks reach what lies underneath. Null gives the whole window back.
    /// </summary>
    void SetClickableArea(Window window, IReadOnlyList<PixelRect>? rectangles);
}

/// <summary>Where there is no X server, as when views are rendered to files and in tests.</summary>
public sealed class NoWindowSystem : IWindowSystem
{
    public static NoWindowSystem Instance { get; } = new();

    public void Configure(Window window, OverlayWindowKind kind)
    {
    }

    public void Activate(Window window) => window.Activate();

    public PixelPoint? GetPointerPosition() => null;

    public void SetClickableArea(Window window, IReadOnlyList<PixelRect>? rectangles)
    {
    }
}

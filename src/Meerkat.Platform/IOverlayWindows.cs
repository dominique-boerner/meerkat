namespace Meerkat.Platform;

/// <summary>How the system is to treat a window of Meerkat.</summary>
public enum OverlayWindowKind
{
    /// <summary>Never takes the keyboard, however it is clicked, and shows in no list of windows.</summary>
    StatusBar,

    /// <summary>Shows in no list of windows, but takes the keyboard like any window.</summary>
    Panel,
}

/// <summary>A rectangle in pixels, not in the units a view is laid out in.</summary>
public readonly record struct PixelRectangle(int X, int Y, int Width, int Height);

/// <summary>
/// What an overlay needs of its windows and the toolkit of the user interface does not offer. A window
/// is named by the handle the system gave it, so nothing here knows that toolkit. Everything is to be
/// called on the UI thread, for a window that exists.
/// </summary>
public interface IOverlayWindows
{
    /// <summary>
    /// Tells the system what kind of window this is. To be called once the window has its handle, and
    /// again whenever it is shown: some systems forget it while a window is hidden.
    /// </summary>
    void Configure(nint window, OverlayWindowKind kind);

    /// <summary>
    /// Limits where the window takes the pointer to these rectangles, in pixels from its top left corner.
    /// Everywhere else clicks reach what lies underneath, and the window may not be drawn there. Null
    /// gives the whole window back.
    /// </summary>
    void SetClickableArea(nint window, IReadOnlyList<PixelRectangle>? rectangles);
}

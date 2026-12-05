namespace Meerkat.Platform;

/// <summary>A point of the desktop in pixels, not in the units a view is laid out in.</summary>
public readonly record struct PixelPosition(int X, int Y);

/// <summary>
/// Where the pointer is on the desktop. The toolkit of the user interface only tells while the pointer
/// is over a window of Meerkat, and what is opened by a key is to appear on the monitor the user works on.
/// </summary>
public interface IPointerPosition
{
    /// <summary>The place of the pointer right now; null where the system does not tell a program.</summary>
    PixelPosition? Current { get; }
}

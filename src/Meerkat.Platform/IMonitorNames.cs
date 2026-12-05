namespace Meerkat.Platform;

/// <summary>
/// What the system calls its monitors. The toolkit of the user interface knows a monitor by the name of
/// its model, which two monitors of the same kind share; a setting that picks a monitor needs a name
/// that only one of them has.
/// </summary>
public interface IMonitorNames
{
    /// <summary>
    /// The name of the monitor that shows this part of the desktop, in pixels; where it lies across
    /// several, the one that shows most of it. Two monitors never have the same name at the same time,
    /// and a monitor keeps its name for as long as the monitors stay connected as they are.
    /// </summary>
    /// <returns>Null where no monitor shows any of it, or where the system has no such name.</returns>
    string? NameAt(PixelRectangle bounds);
}

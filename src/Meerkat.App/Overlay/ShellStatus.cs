using System.Globalization;
using Avalonia;

namespace Meerkat.App.Overlay;

/// <summary>
/// What Meerkat shows, as the answer to the command "status": one line for each thing, a name, a colon and
/// what it is. A check that starts Meerkat reads it, so a line keeps its name and its words.
/// </summary>
public static class ShellStatus
{
    /// <param name="statusBar">Where the window of the status bar is, in pixels of the desktop; null before it exists and where it is switched off.</param>
    public static string Describe(bool isVisible, bool isPanelOpen, bool isSearchOpen, bool isSettingsOpen, PixelRect? statusBar, int widgets) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"visible: {YesNo(isVisible)}\npanel: {OpenClosed(isPanelOpen)}\nsearch: {OpenClosed(isSearchOpen)}\nsettings: {OpenClosed(isSettingsOpen)}\n")
        + (statusBar is { } bar
            ? string.Create(CultureInfo.InvariantCulture, $"status-bar: {bar.X},{bar.Y} {bar.Width}x{bar.Height}\n")
            : "status-bar: none\n")
        + string.Create(CultureInfo.InvariantCulture, $"widgets: {widgets}\n");

    private static string YesNo(bool value) => value ? "yes" : "no";

    private static string OpenClosed(bool value) => value ? "open" : "closed";
}

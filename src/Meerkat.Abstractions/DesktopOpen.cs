using System.Diagnostics;

namespace Meerkat.Abstractions;

/// <summary>Hands a file, a folder or a web address to whatever the desktop opens it with.</summary>
internal static class DesktopOpen
{
    /// <summary>
    /// On Windows the shell decides. Elsewhere the target goes to xdg-open as its only argument, so a file is
    /// opened and never run, whatever its mode bits say.
    /// </summary>
    /// <exception cref="System.ComponentModel.Win32Exception">There is nothing to open it with.</exception>
    public static void Open(string target)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(target) { UseShellExecute = true }
            : new ProcessStartInfo(ProgramPath.Resolve("xdg-open"), [target]) { UseShellExecute = false };
        Process.Start(startInfo)?.Dispose();
    }
}

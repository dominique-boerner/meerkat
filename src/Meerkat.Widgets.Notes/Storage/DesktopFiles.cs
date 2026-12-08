using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>Opens a note or its folder with whatever the desktop opens such a thing with.</summary>
internal static class DesktopFiles
{
    private const int FileNotFound = 2;
    private const string Opener = "xdg-open";
    private const string MacOpener = "/usr/bin/open";

    /// <summary>
    /// On Windows the shell decides. Elsewhere the target goes to the opener of the system as its only argument,
    /// "open" on macOS and xdg-open on Linux: the runtime would run a file that has the executable bit instead
    /// of opening it, and a share or a drive of another system can give that bit to every file.
    /// </summary>
    /// <exception cref="Win32Exception">There is nothing to open it with.</exception>
    public static void Open(string target) =>
        Process.Start(StartInfo(target, OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), Environment.GetEnvironmentVariable("PATH")))
            ?.Dispose();

    /// <summary>
    /// True for a folder that macOS takes for an app by its name: one that ends in ".app", in whatever letter
    /// case. "open" starts such a folder instead of showing it.
    /// </summary>
    internal static bool IsApp(string folder, bool isMacOS) => isMacOS && folder.EndsWith(".app", StringComparison.OrdinalIgnoreCase);

    /// <param name="searchPath">Folders separated by ":"; only those given as a full path count.</param>
    internal static ProcessStartInfo StartInfo(string target, bool isWindows, bool isMacOS, string? searchPath)
    {
        if (isWindows)
        {
            return new ProcessStartInfo(target) { UseShellExecute = true };
        }

        if (isMacOS)
        {
            return new ProcessStartInfo(MacOpener, [target]) { UseShellExecute = false };
        }

        var opener = (searchPath ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)
            .Select(folder => Path.Combine(folder, Opener))
            .FirstOrDefault(File.Exists)
            ?? throw new Win32Exception(FileNotFound, $"'{Opener}' was not found.");
        return new ProcessStartInfo(opener, [target]) { UseShellExecute = false };
    }
}

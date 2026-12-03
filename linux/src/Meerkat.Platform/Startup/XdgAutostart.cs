using Meerkat.App.Startup;

namespace Meerkat.Platform.Startup;

/// <summary>
/// Starts Meerkat on sign-in through an entry in ~/.config/autostart, which every desktop reads and shows
/// among its autostart settings, where the user can switch it off as well.
/// </summary>
/// <param name="executablePath">The program to start, usually <see cref="LinuxApplication.ExecutablePath"/>.</param>
public sealed class XdgAutostart(string executablePath, string? autostartDirectory = null) : IAutostart
{
    private readonly string _path = Path.Combine(
        autostartDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "autostart"),
        LinuxApplication.Id + ".desktop");

    // As on Windows, the entry counts as set wherever it points to. Desktops switch an entry off by marking
    // it instead of removing it.
    public bool IsEnabled =>
        File.Exists(_path) && !File.ReadLines(_path)
            .Select(line => line.Replace(" ", string.Empty, StringComparison.Ordinal))
            .Any(line => line is "Hidden=true" or "X-GNOME-Autostart-enabled=false");

    public void SetEnabled(bool isEnabled)
    {
        if (isEnabled)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, DesktopEntry.ForAutostart(executablePath));
        }
        else if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }
}

using System.IO;
using Microsoft.Win32;

namespace Meerkat.App.Updates;

/// <summary>
/// The entry the setup leaves under "Installed apps". Windows and winget read the installed version from
/// it, and only the setup writes it, so after Meerkat replaced itself the entry would still name the
/// version that was installed first, and winget would offer an update that is already there.
/// </summary>
/// <param name="executablePath">The running program; the entry is only touched if it belongs to this copy.</param>
public sealed class SetupRegistration(
    string? executablePath,
    SemanticVersion version,
    string uninstallKeyPath = SetupRegistration.DefaultUninstallKeyPath)
{
    /// <summary>Follows from the AppId in build/installer/Meerkat.iss, which must never change.</summary>
    public const string DefaultUninstallKeyPath =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F2B8C1E-4D7A-4E3B-9A5C-2E8D1F0B7A46}_is1";

    private const string VersionValue = "DisplayVersion";
    private const string LocationValue = "InstallLocation";

    // The setup writes the numbers twice, under the names Windows and Windows Installer use.
    private static readonly string[] MajorValues = ["MajorVersion", "VersionMajor"];
    private static readonly string[] MinorValues = ["MinorVersion", "VersionMinor"];

    public static SetupRegistration ForCurrentProcess() =>
        new(Environment.ProcessPath, UpdateEnvironment.ForCurrentProcess().InstalledVersion);

    /// <summary>Makes the entry name the version that is running. Does nothing for a copy that was not installed by the setup.</summary>
    /// <returns>True if the entry was changed.</returns>
    public bool Refresh()
    {
        if (Path.GetDirectoryName(executablePath) is not { } directory)
        {
            return false;
        }

        // The setup installs for the current user only, so the entry is never in the part of the registry
        // that needs an administrator.
        using var key = Registry.CurrentUser.OpenSubKey(uninstallKeyPath, writable: true);
        if (key?.GetValue(LocationValue) is not string location || !IsSameDirectory(location, directory))
        {
            return false;
        }

        var current = version.ToString();
        if (key.GetValue(VersionValue) as string == current)
        {
            return false;
        }

        key.SetValue(VersionValue, current);
        SetExisting(key, MajorValues, version.Major);
        SetExisting(key, MinorValues, version.Minor);
        return true;
    }

    private static void SetExisting(RegistryKey key, string[] names, int value)
    {
        foreach (var name in names)
        {
            if (key.GetValue(name) is int)
            {
                key.SetValue(name, value, RegistryValueKind.DWord);
            }
        }
    }

    private static bool IsSameDirectory(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            StringComparison.OrdinalIgnoreCase);
}

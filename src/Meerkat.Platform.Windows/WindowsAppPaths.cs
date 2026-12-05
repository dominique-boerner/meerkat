namespace Meerkat.Platform.Windows;

/// <summary>
/// Settings and the error log are in the roaming profile, plugins in the local one: programs do not
/// belong into a profile that follows the user from computer to computer.
/// </summary>
/// <param name="roamingProfile">What Windows calls %AppData%.</param>
/// <param name="localProfile">What Windows calls %LocalAppData%.</param>
/// <param name="programDirectory">The folder the program is in.</param>
public sealed class WindowsAppPaths(string roamingProfile, string localProfile, string programDirectory) : IAppPaths
{
    private const string FolderName = "Meerkat";

    public WindowsAppPaths()
        : this(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppContext.BaseDirectory)
    {
    }

    public string SettingsFile { get; } = Path.Combine(roamingProfile, FolderName, "settings.json");

    public string ErrorLogFile { get; } = Path.Combine(roamingProfile, FolderName, "error.log");

    public string UserPluginDirectory { get; } = Path.Combine(localProfile, FolderName, "plugins");

    public IReadOnlyList<string> PluginDirectories { get; } =
    [
        Path.Combine(localProfile, FolderName, "plugins"),
        Path.Combine(programDirectory, "plugins"),
    ];

    public string UpdateStagingDirectory { get; } = Path.Combine(localProfile, FolderName, "updates");

    // In the local profile: a socket is of this computer, and must not follow the user to another.
    public string ControlSocket { get; } = Path.Combine(localProfile, FolderName, "meerkat.sock");
}

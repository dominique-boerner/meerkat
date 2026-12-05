namespace Meerkat.Platform.Linux;

/// <summary>
/// The places of Meerkat on Linux, by the base directories of XDG: settings and the error log with the
/// configuration of the user, plugins and downloaded versions with their data.
/// </summary>
/// <param name="configurationHome">What XDG calls XDG_CONFIG_HOME, usually ~/.config.</param>
/// <param name="dataHome">What XDG calls XDG_DATA_HOME, usually ~/.local/share.</param>
/// <param name="runtimeDirectory">
/// What XDG calls XDG_RUNTIME_DIR: a folder of the user alone that is emptied when they sign out. Not
/// every session has one.
/// </param>
/// <param name="programDirectory">The folder the program is in.</param>
public sealed class LinuxAppPaths(string configurationHome, string dataHome, string? runtimeDirectory, string programDirectory) : IAppPaths
{
    private const string FolderName = "Meerkat";

    public LinuxAppPaths()
        : this(
            Folder(Environment.SpecialFolder.ApplicationData),
            Folder(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
            AppContext.BaseDirectory)
    {
    }

    public string SettingsFile { get; } = Path.Combine(configurationHome, FolderName, "settings.json");

    public string ErrorLogFile { get; } = Path.Combine(configurationHome, FolderName, "error.log");

    public string UserPluginDirectory { get; } = Path.Combine(dataHome, FolderName, "plugins");

    public IReadOnlyList<string> PluginDirectories { get; } =
    [
        Path.Combine(dataHome, FolderName, "plugins"),
        Path.Combine(programDirectory, "plugins"),
    ];

    public string UpdateStagingDirectory { get; } = Path.Combine(dataHome, FolderName, "updates");

    // The runtime directory is where a socket belongs; without one the folder of the settings has to do.
    public string ControlSocket { get; } = Path.IsPathRooted(runtimeDirectory)
        ? Path.Combine(runtimeDirectory, "meerkat.sock")
        : Path.Combine(configurationHome, FolderName, "meerkat.sock");

    // .NET reads XDG_CONFIG_HOME and XDG_DATA_HOME for these two folders and falls back to ~/.config and
    // ~/.local/share. Without DoNotVerify a folder that does not exist yet, as on a new account, comes
    // back as an empty text.
    private static string Folder(Environment.SpecialFolder folder) =>
        Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
}

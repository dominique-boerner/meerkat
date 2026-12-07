namespace Meerkat.Platform.MacOS;

/// <summary>
/// The places of Meerkat on macOS: everything of the user in ~/Library/Application Support/Meerkat, as
/// other programs keep theirs, and the error log in ~/Library/Logs, where the app Console looks for logs.
/// </summary>
/// <param name="library">The library of the user, usually ~/Library.</param>
/// <param name="programDirectory">The folder the program is in.</param>
public sealed class MacAppPaths(string library, string programDirectory) : IAppPaths
{
    private const string FolderName = "Meerkat";

    public MacAppPaths()
        : this(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify),
                "Library"),
            AppContext.BaseDirectory)
    {
    }

    public string SettingsFile { get; } = Path.Combine(library, "Application Support", FolderName, "settings.json");

    public string ErrorLogFile { get; } = Path.Combine(library, "Logs", FolderName, "error.log");

    public string UserPluginDirectory { get; } = Path.Combine(library, "Application Support", FolderName, "plugins");

    public IReadOnlyList<string> PluginDirectories { get; } =
    [
        Path.Combine(library, "Application Support", FolderName, "plugins"),
        Path.Combine(programDirectory, "plugins"),
    ];

    public string UpdateStagingDirectory { get; } = Path.Combine(library, "Caches", FolderName, "updates");

    // macOS takes 104 bytes for the path of a socket. The folder of the settings is short enough for any
    // usual name of a user, and belongs to the user alone.
    public string ControlSocket { get; } = Path.Combine(library, "Application Support", FolderName, "meerkat.sock");
}

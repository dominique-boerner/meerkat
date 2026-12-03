namespace Meerkat.Platform;

/// <summary>
/// The places of Meerkat on Linux, with the members of the class of the same name on Windows. They follow
/// the XDG base directories: .NET reads XDG_CONFIG_HOME and XDG_DATA_HOME for the two folders used here.
/// </summary>
public static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), "Meerkat");

    public static string SettingsFile { get; } = Path.Combine(DataDirectory, "settings.json");

    public static string ErrorLogFile { get; } = Path.Combine(DataDirectory, "error.log");

    /// <summary>Where the user installs plugins.</summary>
    public static string UserPluginDirectory { get; } = Path.Combine(
        Folder(Environment.SpecialFolder.LocalApplicationData),
        "Meerkat",
        "plugins");

    /// <summary>Which plugins may be loaded, with the files that were approved.</summary>
    public static string PluginApprovalsFile { get; } = Path.Combine(
        Folder(Environment.SpecialFolder.LocalApplicationData),
        "Meerkat",
        "plugin-approvals.json");

    /// <summary>The user's own folder for plugins, and one next to the program for everybody who uses the computer.</summary>
    public static IReadOnlyList<string> PluginDirectories { get; } = [UserPluginDirectory, Path.Combine(AppContext.BaseDirectory, "plugins")];

    /// <summary>
    /// The socket a second start of Meerkat talks to the running one through. The runtime directory belongs to
    /// the user alone and is emptied when they sign out; without one the settings folder has to do.
    /// </summary>
    public static string ControlSocket { get; } = GetControlSocket(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"), DataDirectory);

    /// <summary>The settings path as it is written in a shell, without the name of the home folder.</summary>
    public static string SettingsFileDisplayPath => Shorten(SettingsFile, Folder(Environment.SpecialFolder.UserProfile));

    internal static string GetControlSocket(string? runtimeDirectory, string fallbackDirectory) =>
        Path.IsPathRooted(runtimeDirectory)
            ? Path.Combine(runtimeDirectory, "meerkat.sock")
            : Path.Combine(fallbackDirectory, "meerkat.sock");

    internal static string Shorten(string path, string home) =>
        home.Length > 1 && path.StartsWith(home + "/", StringComparison.Ordinal) ? "~" + path[home.Length..] : path;

    // Without DoNotVerify a folder that does not exist yet, as on a new account, comes back as an empty text.
    private static string Folder(Environment.SpecialFolder folder) =>
        Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
}

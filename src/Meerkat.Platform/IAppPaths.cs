namespace Meerkat.Platform;

/// <summary>Where Meerkat keeps its files. Each operating system has its own places for them.</summary>
public interface IAppPaths
{
    string SettingsFile { get; }

    string ErrorLogFile { get; }

    /// <summary>Where the user installs plugins.</summary>
    string UserPluginDirectory { get; }

    /// <summary>
    /// The folders plugins are looked for in: the user's own, and one next to the program, where an
    /// administrator can install plugins for everybody who uses the computer.
    /// </summary>
    IReadOnlyList<string> PluginDirectories { get; }

    /// <summary>Where a downloaded version waits until it is installed.</summary>
    string UpdateStagingDirectory { get; }

    /// <summary>
    /// The socket a running Meerkat takes commands over, see <see cref="Remote.SingleInstance"/>. It
    /// belongs to one user on one computer, and its path has to be short: a system takes about a hundred
    /// characters for the path of a socket.
    /// </summary>
    string ControlSocket { get; }
}

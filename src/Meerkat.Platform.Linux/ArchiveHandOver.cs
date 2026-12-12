using System.Reflection;
using System.Runtime.InteropServices;

namespace Meerkat.Platform.Linux;

/// <summary>
/// Hands over the archive of a release. Meerkat does not replace itself on Linux: how it got there
/// differs, as a package, an AppImage or a folder, and each has its own way to be updated. A copy that
/// was unpacked from an archive of a release is told that there is a new one, and gets it.
/// </summary>
/// <param name="isReleaseArchive">True where the running program is the single file an archive of a release holds.</param>
/// <param name="home">The home folder of the user.</param>
/// <param name="configurationHome">Where the desktop keeps what the user set, <c>~/.config</c> unless said otherwise.</param>
public sealed class ArchiveHandOver(bool isReleaseArchive, string home, string configurationHome, ICommandRunner commands) : IUpdateHandOver
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public bool IsSupported => isReleaseArchive;

    public string Instruction => "Quit Meerkat, unpack the archive, and put the Meerkat in it in place of the one that ran.";

    /// <summary>What the desktop says the folder for downloads is, in <c>user-dirs.dirs</c>; <c>~/Downloads</c> where it says nothing.</summary>
    public string DownloadsDirectory
    {
        get
        {
            var file = Path.Combine(configurationHome, "user-dirs.dirs");
            return (File.Exists(file) ? ReadDownloadsDirectory(File.ReadLines(file), home) : null) ?? Path.Combine(home, "Downloads");
        }
    }

    public static ArchiveHandOver ForCurrentProcess()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var configurationHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".config");

        return new ArchiveHandOver(RunsFromReleaseArchive(), home, configurationHome, new SystemCommandRunner());
    }

    /// <summary>True where the running program is the single file an archive of a release holds.</summary>
    internal static bool RunsFromReleaseArchive()
    {
        // Asked of the program and not of its folder: in a single file the assemblies are inside the
        // program and have no location on disk. An AppImage is no archive of a release, whatever it holds.
#pragma warning disable IL3000 // That the location is empty in a single file is what is asked here.
        var isSingleFile = string.IsNullOrEmpty((Assembly.GetEntryAssembly() ?? typeof(ArchiveHandOver).Assembly).Location);
#pragma warning restore IL3000
        var isAppImage = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 };

        // A release has an archive for x64 only.
        return isSingleFile && !isAppImage && RuntimeInformation.ProcessArchitecture == Architecture.X64;
    }

    public string AssetName(SemanticVersion version, bool selfContained) =>
        $"Meerkat-{version}-linux-x64{(selfContained ? "-self-contained" : string.Empty)}.tar.gz";

    /// <summary>
    /// Shows the archive where the files are looked at, with the archive chosen. Where no file manager
    /// answers to that, the folder is opened.
    /// </summary>
    public void Show(string path)
    {
        try
        {
            var shown = commands.Run(
                "dbus-send",
                [
                    "--session",
                    "--print-reply",
                    "--dest=org.freedesktop.FileManager1",
                    "/org/freedesktop/FileManager1",
                    "org.freedesktop.FileManager1.ShowItems",
                    "array:string:" + new Uri(path).AbsoluteUri,
                    "string:",
                ],
                input: null,
                Timeout);
            if (shown.ExitCode == 0)
            {
                return;
            }
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or TimeoutException or InvalidOperationException)
        {
            // No dbus-send, or no file manager that answers: the folder is opened below.
        }

        var folder = Path.GetDirectoryName(path) ?? throw new ArgumentException("The file has no folder.", nameof(path));
        var opened = commands.Run("xdg-open", [folder], input: null, Timeout);
        if (opened.ExitCode != 0)
        {
            throw new InvalidOperationException($"The folder {folder} could not be opened: {opened.Error.Trim()}");
        }
    }

    /// <summary>The folder a line such as <c>XDG_DOWNLOAD_DIR="$HOME/Downloads"</c> names; null where no line names one.</summary>
    internal static string? ReadDownloadsDirectory(IEnumerable<string> lines, string home)
    {
        const string Key = "XDG_DOWNLOAD_DIR=";
        foreach (var line in lines.Select(line => line.Trim()))
        {
            if (!line.StartsWith(Key, StringComparison.Ordinal))
            {
                continue;
            }

            var value = line[Key.Length..].Trim().Trim('"');
            if (value.StartsWith("$HOME/", StringComparison.Ordinal))
            {
                return Path.Combine(home, value["$HOME/".Length..]);
            }

            // The desktop writes the home folder itself where the user has no folder for downloads.
            return value.StartsWith('/') && value.TrimEnd('/') != home.TrimEnd('/') ? value : null;
        }

        return null;
    }
}

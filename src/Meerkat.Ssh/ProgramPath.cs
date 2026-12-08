using System.ComponentModel;
using System.IO;
using System.Runtime.Versioning;

namespace Meerkat.Ssh;

/// <summary>Where a program that is asked for by name is.</summary>
internal static class ProgramPath
{
    private const int FileNotFound = 2;
    private const UnixFileMode Executable = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>
    /// What to start for the given name. A name without a folder is looked up in the folders of PATH only:
    /// handed on as it is, it would be looked for in the folder of Meerkat and in the current folder first.
    /// </summary>
    /// <exception cref="Win32Exception">No folder of PATH holds a program of this name.</exception>
    public static string Resolve(string fileName) =>
        OperatingSystem.IsWindows()
            ? FindOnWindows(fileName, Environment.GetEnvironmentVariable("PATH"), File.Exists)
            : Find(fileName, Environment.GetEnvironmentVariable("PATH"));

    /// <param name="searchPath">Folders separated by ":"; only those given as a full path count.</param>
    [UnsupportedOSPlatform("windows")]
    internal static string Find(string fileName, string? searchPath)
    {
        if (fileName.Contains('/'))
        {
            return fileName;
        }

        return (searchPath ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)
            .Select(folder => Path.Combine(folder, fileName))
            .FirstOrDefault(IsExecutable)
            ?? throw new Win32Exception(FileNotFound, $"'{fileName}' was not found.");
    }

    /// <summary>
    /// The same for Windows. Its rules are written out here and the files come from <paramref name="exists"/>,
    /// so that the tests can try them on every system.
    /// </summary>
    /// <param name="searchPath">Folders separated by ";"; only those given as a full path count.</param>
    /// <param name="exists">Whether a file is there, without opening it: "wt.exe" is an alias that cannot be read.</param>
    internal static string FindOnWindows(string fileName, string? searchPath, Func<string, bool> exists)
    {
        if (fileName.AsSpan().ContainsAny('\\', '/', ':'))
        {
            return fileName;
        }

        // Windows adds this to a name that has no extension, which is how "docker" is found.
        var program = fileName.Contains('.') ? fileName : fileName + ".exe";

        // A folder may be wrapped in quotes, which no name of a folder has in it.
        return (searchPath ?? string.Empty)
            .Split(';')
            .Select(folder => folder.Replace("\"", string.Empty, StringComparison.Ordinal).Trim())
            .Where(IsFullWindowsPath)
            .Select(folder => $"{folder.TrimEnd('\\', '/')}\\{program}")
            .FirstOrDefault(exists)
            ?? throw new Win32Exception(FileNotFound, $"'{fileName}' was not found.");
    }

    // "C:\Tools" or "\\server\tools". "\tools" and "C:tools" are not: they depend on the current drive and folder.
    private static bool IsFullWindowsPath(string folder) =>
        folder is [var drive, ':', '\\' or '/', ..]
            ? char.IsAsciiLetter(drive)
            : folder is ['\\' or '/', '\\' or '/', not ('\\' or '/'), ..];

    [UnsupportedOSPlatform("windows")]
    private static bool IsExecutable(string file) => File.Exists(file) && (File.GetUnixFileMode(file) & Executable) != 0;
}

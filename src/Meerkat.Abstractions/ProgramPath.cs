using System.ComponentModel;
using System.IO;
using System.Runtime.Versioning;

namespace Meerkat.Abstractions;

/// <summary>Where a program that is asked for by name is.</summary>
internal static class ProgramPath
{
    private const int FileNotFound = 2;
    private const UnixFileMode Executable = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>
    /// What to start for the given name. Off Windows a name without a folder is looked up in the folders of PATH
    /// only, as a shell does it; on Windows it is handed on as it is.
    /// </summary>
    /// <exception cref="Win32Exception">No folder of PATH holds a program of this name.</exception>
    public static string Resolve(string fileName) =>
        OperatingSystem.IsWindows() ? fileName : Find(fileName, Environment.GetEnvironmentVariable("PATH"));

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

    [UnsupportedOSPlatform("windows")]
    private static bool IsExecutable(string file) => File.Exists(file) && (File.GetUnixFileMode(file) & Executable) != 0;
}

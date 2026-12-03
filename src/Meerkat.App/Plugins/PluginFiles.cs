using System.IO;
using System.Security.Cryptography;

namespace Meerkat.App.Plugins;

/// <summary>What the folder of a plugin holds: the SHA-256 of every file, by its path within the folder.</summary>
public static class PluginFiles
{
    // Windows does not tell names apart by case; the names a plugin asks for need not be written as on disk.
    public static StringComparer PathComparer { get; } = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // Hidden files count like any other: a library can be loaded whether or not Explorer shows it.
    private static readonly EnumerationOptions Everything = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
    };

    public static IReadOnlyDictionary<string, string> Hash(string directory) =>
        Directory.EnumerateFiles(directory, "*", Everything)
            .ToDictionary(path => NameOf(directory, path), HashFile, PathComparer);

    /// <summary>The path of a file within the folder, written the same way on every system.</summary>
    public static string NameOf(string directory, string path) => Path.GetRelativePath(directory, path).Replace('\\', '/');

    public static bool AreSame(IReadOnlyDictionary<string, string> approved, IReadOnlyDictionary<string, string> found) =>
        approved.Count == found.Count
        && found.All(file => approved.TryGetValue(file.Key, out var hash) && string.Equals(hash, file.Value, StringComparison.OrdinalIgnoreCase));

    public static string HashStream(Stream content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static string HashFile(string path)
    {
        // Whoever else has the file open does not keep it from being read here.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return HashStream(stream);
    }
}

using System.IO;
using System.Security.Cryptography;

namespace Meerkat.App.Plugins;

/// <summary>
/// What Meerkat notes in the folder of a plugin it installed from a list: which list that was. Only
/// such a plugin is kept up to date without a click. One that was copied into the folder by hand is
/// its author's, and a release must not take the place of a build somebody works on.
/// </summary>
public static class PluginOrigin
{
    /// <summary>The file the note is kept in, next to the assembly of the plugin.</summary>
    public const string FileName = ".from-list";

    // An address and a hash; more is not a note.
    private const int MaxLength = 4096;

    /// <summary>
    /// Notes that the plugin in the folder was installed from the list. With no list, a note that is
    /// there goes: a download may bring a file of that name, and what it says about itself does not count.
    /// </summary>
    /// <param name="directory">The folder of the plugin, with its assembly in it.</param>
    public static void Note(string directory, string id, Uri? list)
    {
        var file = Path.Combine(directory, FileName);
        if (list is null)
        {
            File.Delete(file);
            return;
        }

        File.WriteAllLines(file, [list.AbsoluteUri, Hash(Path.Combine(directory, id + ".dll"))]);
    }

    /// <summary>
    /// The list the plugin in the folder was installed from; null if nothing was noted. The note names
    /// the assembly it was written for by its SHA-256: a build that was copied over the files leaves
    /// the note where it is, and is no plugin of the list.
    /// </summary>
    public static Uri? Read(string directory, string id)
    {
        try
        {
            var file = new FileInfo(Path.Combine(directory, FileName));
            if (!file.Exists || file.Length > MaxLength)
            {
                return null;
            }

            return File.ReadAllLines(file.FullName) is [var address, var hash]
                && PluginList.TryAddress(address, out var list)
                && string.Equals(hash, Hash(Path.Combine(directory, id + ".dll")), StringComparison.Ordinal)
                    ? list
                    : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}

using System.Text;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>What a file name has to satisfy to work on every system a folder of notes may be synchronized to.</summary>
internal static class PortableFileNames
{
    // What most file systems of Linux hold, counted in bytes of UTF-8.
    private const int MaximumBytes = 255;
    private const string ForbiddenCharacters = "<>:\"/\\|?*";

    public static bool IsAllowedOnWindows(string name, string extension)
    {
        if (name.Length == 0
            || name.EndsWith('.')
            || name.EndsWith(' ')
            || name.Any(character => character < ' ' || ForbiddenCharacters.Contains(character))
            || Encoding.UTF8.GetByteCount(name + extension) > MaximumBytes)
        {
            return false;
        }

        // Names of devices are taken by Windows, also with an extension: "con.md" is the console there.
        var stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL")
            && !(stem.Length == 4
                && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                && "0123456789¹²³".Contains(stem[3]));
    }
}

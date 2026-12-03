using System.IO;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>
/// Names of notes and folders as the widget passes them around: the path below the folder of the notes,
/// with "/" between its parts and without the extension of the file. "Work/Ideas" is the note "Ideas" in
/// the folder "Work"; the empty text is the top level.
/// </summary>
public static class NotePath
{
    public const char Separator = '/';

    /// <summary>The top level: the folder of the notes itself.</summary>
    public const string Root = "";

    /// <summary>
    /// Whether two paths are the same. Only on Windows is that regardless of the letter case; elsewhere
    /// "Work" and "work" are two folders, which another program may well have put next to each other.
    /// </summary>
    public static StringComparison Comparison { get; } = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary><see cref="Comparison"/> for sets and dictionaries.</summary>
    public static StringComparer Comparer { get; } = StringComparer.FromComparison(Comparison);

    /// <summary>The folder a note or a folder is in; <see cref="Root"/> for one at the top level.</summary>
    public static string Folder(string path) => path.LastIndexOf(Separator) is var at and >= 0 ? path[..at] : Root;

    /// <summary>The last part of a path: the title of a note, the name of a folder.</summary>
    public static string Leaf(string path) => path[(path.LastIndexOf(Separator) + 1)..];

    public static string Combine(string folder, string leaf) => folder.Length == 0 ? leaf : folder + Separator + leaf;

    /// <summary>How many folders a path is below the top level.</summary>
    public static int Depth(string path) => path.Count(character => character == Separator);

    /// <summary>True if the path is the folder itself or anything below it. Everything is within <see cref="Root"/>.</summary>
    public static bool IsWithin(string path, string folder) =>
        folder.Length == 0
        || string.Equals(path, folder, Comparison)
        || path.StartsWith(folder + Separator, Comparison);

    /// <summary>The path something has after the folder it is within was moved or renamed.</summary>
    public static string Rebase(string path, string folder, string newFolder) => newFolder + path[folder.Length..];

    /// <summary>
    /// True if every part of the path can name a file or a folder that the widget shows: not empty, no
    /// character the file system refuses, no dot at either end. That rules out ".." as well.
    /// </summary>
    public static bool IsValid(string path) => path.Length > 0 && path.Split(Separator).All(IsValidPart);

    private static bool IsValidPart(string part) =>
        part.Length > 0
        && part == part.Trim()
        && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !part.StartsWith('.')
        && !part.EndsWith('.');
}

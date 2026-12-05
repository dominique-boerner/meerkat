using System.Globalization;
using System.IO;
using System.Text;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>
/// The trash of a Linux desktop, as the freedesktop.org specification describes it: the file in "files" and,
/// in "info", where it came from, so that it can be restored.
/// </summary>
/// <param name="directory">The trash itself, for the user's own usually ~/.local/share/Trash.</param>
internal sealed class FreedesktopTrash(string directory)
{
    public static FreedesktopTrash ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Trash"));

    /// <summary>Moves the file or the folder into the trash, also from another file system.</summary>
    /// <exception cref="IOException">It could not be moved.</exception>
    public void Move(string path)
    {
        var source = Path.GetFullPath(path);
        var files = Directory.CreateDirectory(Path.Combine(directory, "files")).FullName;
        var info = Directory.CreateDirectory(Path.Combine(directory, "info")).FullName;

        for (var number = 1; ; number++)
        {
            var name = number == 1
                ? Path.GetFileName(source)
                : $"{Path.GetFileNameWithoutExtension(source)}.{number}{Path.GetExtension(source)}";
            var target = Path.Combine(files, name);
            var record = Path.Combine(info, name + ".trashinfo");
            if (File.Exists(target) || Directory.Exists(target) || File.Exists(record))
            {
                continue;
            }

            // Written first and only if new: it is what claims the name against other programs.
            using (var stream = new FileStream(record, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(Encoding.UTF8.GetBytes(Describe(source, DateTime.Now)));
            }

            try
            {
                if (Directory.Exists(source))
                {
                    MoveFolder(source, target);
                }
                else
                {
                    File.Move(source, target);
                }
            }
            catch
            {
                // The record stays if something arrived, such as a folder that could only partly be removed.
                if (!File.Exists(target) && !Directory.Exists(target))
                {
                    File.Delete(record);
                }

                throw;
            }

            return;
        }
    }

    // A folder cannot be renamed to another file system, as File.Move does for a file.
    private static void MoveFolder(string source, string target)
    {
        try
        {
            Directory.Move(source, target);
        }
        catch (IOException) when (Directory.Exists(source) && !Directory.Exists(target))
        {
            CopyThenRemove(source, target);
        }
    }

    /// <summary>Copies a folder with all that is in it, and removes it only once all of it has arrived.</summary>
    internal static void CopyThenRemove(string source, string target)
    {
        try
        {
            Copy(new DirectoryInfo(source), target);
        }
        catch
        {
            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }

            throw;
        }

        Directory.Delete(source, recursive: true);
    }

    private static void Copy(DirectoryInfo source, string target)
    {
        Directory.CreateDirectory(target);

        // Nothing may be left out: hidden files neither, and what cannot be read has to stop the move.
        var everything = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
        foreach (var entry in source.EnumerateFileSystemInfos("*", everything))
        {
            var copy = Path.Combine(target, entry.Name);
            if (entry.LinkTarget is { } linked)
            {
                // A link stays a link; what it leads to is not part of the folder.
                File.CreateSymbolicLink(copy, linked);
            }
            else if (entry is DirectoryInfo folder)
            {
                Copy(folder, copy);
            }
            else
            {
                File.Copy(entry.FullName, copy);
            }
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(target, source.UnixFileMode);
        }
    }

    private static string Describe(string path, DateTime deletedAt) =>
        "[Trash Info]\n"
        + $"Path={string.Join('/', path.Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString))}\n"
        + $"DeletionDate={deletedAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}\n";
}

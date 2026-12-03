using System.Globalization;
using System.IO;
using System.Text;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>
/// The trash of a Linux desktop, as the freedesktop.org specification describes it: the file in "files" and,
/// in "info", where it came from, so that it can be restored.
/// </summary>
/// <param name="directory">The trash itself, for the user's own usually ~/.local/share/Trash.</param>
public sealed class FreedesktopTrash(string directory)
{
    public static FreedesktopTrash ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Trash"));

    /// <summary>Moves the file into the trash, also from another file system.</summary>
    /// <exception cref="IOException">The file could not be moved.</exception>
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
                File.Move(source, target);
            }
            catch
            {
                File.Delete(record);
                throw;
            }

            return;
        }
    }

    private static string Describe(string path, DateTime deletedAt) =>
        "[Trash Info]\n"
        + $"Path={string.Join('/', path.Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString))}\n"
        + $"DeletionDate={deletedAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}\n";
}

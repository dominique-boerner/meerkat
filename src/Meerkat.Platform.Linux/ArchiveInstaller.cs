using System.Formats.Tar;
using System.IO.Compression;

namespace Meerkat.Platform.Linux;

/// <summary>
/// Puts the program of a new release in place of the one that runs. What it is given is the archive
/// of the release, which Meerkat downloaded and checked against the published checksums. Linux lets a
/// running file be replaced by renaming the new one onto it, so nothing is moved aside and nothing is
/// left behind.
/// </summary>
/// <param name="executablePath">The program that runs; null where that is not known.</param>
/// <param name="isReleaseArchive">True where the running program is the single file an archive of a release holds.</param>
/// <param name="canWrite">Tells whether a folder may be written to; defaults to trying it.</param>
public sealed class ArchiveInstaller(string? executablePath, bool isReleaseArchive, Func<string, bool>? canWrite = null) : IUpdateInstaller
{
    /// <summary>The program in an archive of a release.</summary>
    public const string ProgramName = "Meerkat";

    // More than a Meerkat that brings its runtime is by far; an archive that unpacks to more is none of a release.
    private const long MaxProgramBytes = 1024L * 1024 * 1024;
    private const long MaxTextBytes = 1024 * 1024;
    private const string IncomingSuffix = ".new";

    // What an archive of a release holds besides the program. They are replaced where they lie beside it.
    private static readonly string[] Texts = ["LICENSE", "README.md"];

    /// <summary>
    /// True for the program of a release in a folder its user may write to. A copy a package manager
    /// installed lies where only root may write, and is updated by that package manager; Meerkat does
    /// not ask for root.
    /// </summary>
    public bool IsSupported =>
        isReleaseArchive
        && executablePath is not null
        && Path.GetDirectoryName(executablePath) is { } folder
        && (canWrite ?? CanWrite)(folder);

    public bool InstallsRelease => true;

    public static ArchiveInstaller ForCurrentProcess() => new(LinuxApplication.ExecutablePath, ArchiveHandOver.RunsFromReleaseArchive());

    /// <param name="stagedPath">The archive of the new release, a <c>.tar.gz</c>.</param>
    public void Install(string stagedPath)
    {
        if (!IsSupported || executablePath is null)
        {
            throw new InvalidOperationException("This copy of Meerkat does not replace itself.");
        }

        var folder = Path.GetDirectoryName(executablePath)!;
        var incoming = executablePath + IncomingSuffix;
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var hasProgram = false;
        try
        {
            using (var file = File.OpenRead(stagedPath))
            using (var unzipped = new GZipStream(file, CompressionMode.Decompress))
            using (var archive = new TarReader(unzipped))
            {
                while (archive.GetNextEntry() is { } entry)
                {
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null)
                    {
                        continue;
                    }

                    // Only the name of a file is taken from the archive, never where it says the file goes.
                    var name = entry.Name.Replace('\\', '/').Split('/')[^1];
                    if (name == ProgramName && !hasProgram)
                    {
                        Copy(entry.DataStream, incoming, MaxProgramBytes);
                        hasProgram = true;
                    }
                    else if (Texts.Contains(name) && !texts.ContainsKey(name) && File.Exists(Path.Combine(folder, name)))
                    {
                        var text = Path.Combine(folder, "." + name + IncomingSuffix);
                        Copy(entry.DataStream, text, MaxTextBytes);
                        texts[name] = text;
                    }
                }
            }

            if (!hasProgram)
            {
                throw new InvalidDataException($"The archive holds no {ProgramName}.");
            }

            if (!OperatingSystem.IsWindows())
            {
                // A program, whatever the archive says its rights are: readable and startable by all, writable by its owner.
                File.SetUnixFileMode(
                    incoming,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }

            // The program first: with it in place the update is done, whatever becomes of the texts.
            File.Move(incoming, executablePath, overwrite: true);
            foreach (var (name, text) in texts)
            {
                File.Move(text, Path.Combine(folder, name), overwrite: true);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
        {
            throw new InvalidOperationException($"The archive of the release cannot be read: {exception.Message}", exception);
        }
        finally
        {
            foreach (var leftover in texts.Values.Append(incoming))
            {
                File.Delete(leftover);
            }
        }
    }

    public void RemoveLeftovers()
    {
        if (executablePath is null)
        {
            return;
        }

        try
        {
            // Of an installation that was ended halfway, as when the computer was switched off.
            File.Delete(executablePath + IncomingSuffix);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Not ours to remove: it is in nobody's way.
        }
    }

    private static void Copy(Stream from, string path, long maxBytes)
    {
        using var to = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];
        long written = 0;
        int read;
        while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
        {
            // Counted as it is unpacked: what an archive says about a size is not what it unpacks to.
            written += read;
            if (written > maxBytes)
            {
                throw new InvalidDataException($"{Path.GetFileName(path)} is larger than a file of a release is.");
            }

            to.Write(buffer, 0, read);
        }
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, ".meerkat-write-" + Guid.NewGuid().ToString("N")[..8]);
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

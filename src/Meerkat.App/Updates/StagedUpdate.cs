using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Meerkat.Platform;

namespace Meerkat.App.Updates;

/// <summary>
/// A download as it waits to be installed: a folder named after its version, with the archive of the release,
/// the list of checksums and the signature of that list, each as it was published.
/// </summary>
public static class StagedUpdate
{
    public const string ExecutableName = "Meerkat.exe";

    private const string ArchiveCopySuffix = ".zip";

    /// <summary>
    /// Writes the executable of the newest download to <paramref name="destinationPath"/>, for the program
    /// that runs with administrator rights to put it in place. The downloads are in a folder any program of
    /// the user can change, and whoever starts the program can say anything on its command line. So nothing
    /// is taken from either as it is: the list of checksums must be signed with a key built into this
    /// version, the archive must be the one the list names for a later version than this one, and the
    /// executable comes out of a copy of the archive that nobody else can open.
    /// </summary>
    /// <param name="destinationPath">A file in a folder only administrators can change.</param>
    /// <exception cref="InvalidDataException">There is no download, or it is not what the author published.</exception>
    public static void WriteVerifiedExecutable(UpdateEnvironment environment, string destinationPath)
    {
        if (environment.SigningKeys is not { Count: > 0 } keys)
        {
            throw new InvalidDataException("This version has no key to check an update with.");
        }

        var version = FindNewest(environment) ?? throw new InvalidDataException("No later version is downloaded.");
        var directory = Path.Combine(environment.StagingDirectory, version.Name);
        var assetName = GitHubReleaseParser.GetAssetName(version.Version, environment.IsSelfContained);
        var archivePath = Path.Combine(directory, assetName);
        var checksumsPath = Path.Combine(directory, GitHubReleaseParser.ChecksumsFileName);
        var signaturePath = Path.Combine(directory, GitHubReleaseParser.SignatureFileName);
        if (!File.Exists(archivePath) || !File.Exists(checksumsPath) || !File.Exists(signaturePath))
        {
            throw new InvalidDataException("The download is not complete.");
        }

        var checksums = File.ReadAllBytes(checksumsPath);
        if (!UpdateSignature.IsValid(keys, checksums, File.ReadAllBytes(signaturePath)))
        {
            throw new InvalidDataException("The signature of the release does not match.");
        }

        // The list names every download with its version. An older release, which is signed as well, has no
        // entry under the name of a later one, so it cannot pass for it.
        var expectedHash = ChecksumFile.FindHash(Encoding.UTF8.GetString(checksums), assetName)
            ?? throw new InvalidDataException($"The release provides no checksum for {assetName}.");

        // Opened for this program alone and gone when it is closed: what is judged here is what is unpacked,
        // and a file that is not the archive of a release is never there for anybody else to read.
        using var copy = new FileStream(
            destinationPath + ArchiveCopySuffix,
            FileMode.Create,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.DeleteOnClose);
        using (var archive = File.OpenRead(archivePath))
        {
            archive.CopyTo(copy);
        }

        copy.Position = 0;
        if (!string.Equals(expectedHash, Convert.ToHexStringLower(SHA256.HashData(copy)), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The downloaded file does not match its published checksum.");
        }

        copy.Position = 0;
        using var zip = new ZipArchive(copy, ZipArchiveMode.Read, leaveOpen: true);
        var executable = zip.GetEntry(ExecutableName)
            ?? throw new InvalidDataException($"The release archive does not contain {ExecutableName}.");
        executable.ExtractToFile(destinationPath, overwrite: true);
    }

    /// <summary>The folder of the latest version that is later than the installed one, by its name.</summary>
    private static (SemanticVersion Version, string Name)? FindNewest(UpdateEnvironment environment)
    {
        if (!Directory.Exists(environment.StagingDirectory))
        {
            return null;
        }

        (SemanticVersion Version, string Name)? newest = null;
        foreach (var name in Directory.GetDirectories(environment.StagingDirectory).Select(Path.GetFileName).OfType<string>())
        {
            if (SemanticVersion.TryParse(name, out var version)
                && version > environment.InstalledVersion
                && (newest is null || version > newest.Value.Version))
            {
                newest = (version, name);
            }
        }

        return newest;
    }
}

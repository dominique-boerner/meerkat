using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Meerkat.App.Diagnostics;
using Meerkat.App.Settings;
using Meerkat.App.Updates;
using Meerkat.Platform;

namespace Meerkat.Tests.App;

internal sealed class FakeReleaseFeed : IReleaseFeed
{
    private readonly byte[] _archive = CreateArchive("Meerkat.exe", "new version");

    public ReleaseInfo? Latest { get; set; }

    public Exception? CheckFailure { get; set; }

    /// <summary>Overrides the published checksum, e.g. to simulate a corrupted download.</summary>
    public string? PublishedHash { get; set; }

    public int Downloads { get; private set; }

    /// <summary>Signs the published checksums, as the release workflow does with the key of the author.</summary>
    public ECDsa? SigningKey { get; set; }

    /// <summary>Publishes this as the signature, e.g. one of other content.</summary>
    public byte[]? PublishedSignature { get; set; }

    public static ReleaseInfo CreateRelease(string version, string notes = "") => new(
        Parse(version),
        notes,
        $"https://github.com/dominique-boerner/meerkat/releases/tag/v{version}",
        $"Meerkat-{version}-win-x64.zip",
        "https://example.invalid/archive",
        AssetSize: 1000,
        "https://example.invalid/checksums");

    public static SemanticVersion Parse(string version) =>
        SemanticVersion.TryParse(version, out var parsed) ? parsed : throw new FormatException(version);

    public Task<ReleaseInfo?> GetLatestAsync(bool includePrerelease, bool selfContained, CancellationToken cancellationToken) =>
        CheckFailure is null ? Task.FromResult(Latest) : Task.FromException<ReleaseInfo?>(CheckFailure);

    public async Task DownloadAsync(string url, string destinationPath, IProgress<long> progress, CancellationToken cancellationToken)
    {
        Downloads++;
        await File.WriteAllBytesAsync(destinationPath, _archive, cancellationToken);
        progress.Report(_archive.Length);
    }

    public Task<string> GetTextAsync(string url, CancellationToken cancellationToken) => Task.FromResult(Checksums);

    public Task<byte[]> GetBytesAsync(string url, CancellationToken cancellationToken)
    {
        var content = Encoding.ASCII.GetBytes(Checksums);
        return Task.FromResult(url == Latest?.SignatureUrl
            ? PublishedSignature ?? SigningKey!.SignData(content, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)
            : content);
    }

    private string Checksums => $"{PublishedHash ?? Convert.ToHexStringLower(SHA256.HashData(_archive))}  {Latest?.AssetName}\n";

    private static byte[] CreateArchive(string entryName, string content)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(archive.CreateEntry(entryName).Open()))
        {
            writer.Write(content);
        }

        return stream.ToArray();
    }
}

internal sealed class FakeUpdateInstaller : IUpdateInstaller
{
    public bool IsSupported { get; set; } = true;

    public bool NeedsAdministrator { get; set; }

    /// <summary>True for an installer that takes the file of a release as it is, such as a disk image.</summary>
    public bool InstallsRelease { get; set; }

    public List<string> Installed { get; } = [];

    public Exception? InstallFailure { get; set; }

    public void Install(string stagedPath)
    {
        if (InstallFailure is not null)
        {
            throw InstallFailure;
        }

        Installed.Add(stagedPath);
    }

    public void RemoveLeftovers()
    {
    }
}

/// <summary>Stands in for a system that hands a download to the user instead of installing it.</summary>
internal sealed class FakeUpdateHandOver(string downloadsDirectory) : IUpdateHandOver
{
    public bool IsSupported { get; set; }

    public string Instruction => "Put the new one in place of the old one.";

    public string DownloadsDirectory => downloadsDirectory;

    public List<string> Shown { get; } = [];

    public Exception? ShowFailure { get; set; }

    public string AssetName(SemanticVersion version, bool selfContained) => $"Meerkat-{version}-test.pkg";

    public void Show(string path)
    {
        if (ShowFailure is not null)
        {
            throw ShowFailure;
        }

        Shown.Add(path);
    }
}

/// <summary>Wires an <see cref="UpdateService"/> to fakes and a throwaway directory.</summary>
internal sealed class UpdateTestContext : IDisposable
{
    private readonly string _directory;
    private readonly bool _ownsDirectory;

    /// <param name="previousSession">Shares its files, standing in for an earlier run of the application.</param>
    /// <param name="signingKeys">Public keys built into the installed version.</param>
    /// <param name="handsOver">True for a system that does not install a new version and hands the download over.</param>
    /// <param name="installsRelease">True for a system that installs the file of a release as it is, and hands it over where it cannot.</param>
    public UpdateTestContext(
        string installedVersion = "1.0.0",
        bool isSupported = true,
        UpdateTestContext? previousSession = null,
        IReadOnlyList<string>? signingKeys = null,
        bool handsOver = false,
        bool installsRelease = false)
    {
        _ownsDirectory = previousSession is null;
        _directory = previousSession?._directory
            ?? Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));
        Installer.IsSupported = isSupported && !handsOver;
        Installer.InstallsRelease = installsRelease;
        HandOver = new FakeUpdateHandOver(Path.Combine(_directory, "downloads")) { IsSupported = handsOver || installsRelease };
        Settings = new SettingsService(Path.Combine(_directory, "settings.json"));
        Service = new UpdateService(
            Feed,
            Installer,
            HandOver,
            Settings,
            new UpdateEnvironment(FakeReleaseFeed.Parse(installedVersion), IsSelfContained: false, Path.Combine(_directory, "updates"), signingKeys),
            new ErrorLog(Path.Combine(_directory, "error.log")));
        ViewModel = new UpdateViewModel(Service, Settings);
    }

    /// <summary>Where downloads are kept, one folder per version.</summary>
    public string StagingDirectory => Path.Combine(_directory, "updates");

    public FakeReleaseFeed Feed { get; } = new();

    public FakeUpdateInstaller Installer { get; } = new();

    public FakeUpdateHandOver HandOver { get; }

    /// <summary>Where a download that is handed over is put.</summary>
    public string DownloadsDirectory => Path.Combine(_directory, "downloads");

    public SettingsService Settings { get; }

    public UpdateService Service { get; }

    public UpdateViewModel ViewModel { get; }

    public void Dispose()
    {
        if (_ownsDirectory && Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Meerkat.App.Updates;

namespace Meerkat.Tests.App;

/// <summary>
/// What the program checks when it was started with administrator rights to put an update in place. Nobody
/// tells it what to install: it looks for the download itself and takes only what the author signed and what
/// is newer than itself. The keys here are made up per run.
/// </summary>
public sealed class StagedUpdateTests : IDisposable
{
    private const string Installed = "1.0.0";
    private const string Downloaded = "1.1.0";
    private const string Archive = "Meerkat-1.1.0-win-x64.zip";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly UpdateTestContext _context;
    private readonly string _programFolder;

    public StagedUpdateTests()
    {
        _context = new UpdateTestContext(Installed, signingKeys: [_key.ExportSubjectPublicKeyInfoPem()]);
        _context.Settings.Current.Updates.DownloadInBackground = false;
        _context.Feed.Latest = Signed();
        _context.Feed.SigningKey = _key;
        _context.Installer.NeedsAdministrator = true;

        // Stands for the folder of the program, which only administrators can change.
        _programFolder = Path.Combine(Path.GetDirectoryName(_context.StagingDirectory)!, "program");
        Directory.CreateDirectory(_programFolder);
    }

    private string Incoming => Path.Combine(_programFolder, "Meerkat.exe.new");

    private string Download => Path.Combine(_context.StagingDirectory, Downloaded);

    public void Dispose()
    {
        _context.Dispose();
        _key.Dispose();
    }

    [Fact]
    public async Task TheDownloadOfASignedRelease_IsWrittenOut()
    {
        await CheckAndDownload(_context);

        StagedUpdate.WriteVerifiedExecutable(Environment(Installed), Incoming);

        // Nothing but the executable stays in the folder of the program.
        Assert.Equal("new version", File.ReadAllText(Incoming));
        Assert.Equal([Incoming], Directory.GetFileSystemEntries(_programFolder));
    }

    [Fact]
    public async Task AnArchiveThatWasChanged_IsRefused()
    {
        await CheckAndDownload(_context);
        File.WriteAllBytes(Path.Combine(Download, Archive), Zip("another program"));

        AssertRefused(Environment(Installed));
    }

    [Fact]
    public async Task AnArchiveWithAListOfChecksumsThatFitsIt_IsRefusedWithoutTheSignatureOfTheAuthor()
    {
        await CheckAndDownload(_context);
        var archive = Zip("another program");
        File.WriteAllBytes(Path.Combine(Download, Archive), archive);
        File.WriteAllText(Path.Combine(Download, "SHA256SUMS.txt"), $"{Convert.ToHexStringLower(SHA256.HashData(archive))}  {Archive}\n");

        AssertRefused(Environment(Installed));

        // Neither with a signature of somebody else, nor with something that is none.
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var checksums = File.ReadAllBytes(Path.Combine(Download, "SHA256SUMS.txt"));
        File.WriteAllBytes(
            Path.Combine(Download, "SHA256SUMS.txt.sig"),
            other.SignData(checksums, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        AssertRefused(Environment(Installed));

        File.WriteAllText(Path.Combine(Download, "SHA256SUMS.txt.sig"), "<html>not found</html>");
        AssertRefused(Environment(Installed));
    }

    [Theory]
    [InlineData("1.1.0")]
    [InlineData("2.0.0")]
    public async Task AReleaseThatIsNotNewerThanTheProgram_IsRefused(string installed)
    {
        await CheckAndDownload(_context);

        AssertRefused(Environment(installed));
    }

    [Fact]
    public async Task AReleaseFiledUnderALaterVersion_IsRefused()
    {
        // What the author once signed stays signed: an old release must not pass for a new one.
        await CheckAndDownload(_context);
        var later = Path.Combine(_context.StagingDirectory, "9.0.0");
        Directory.Move(Download, later);
        File.Move(Path.Combine(later, Archive), Path.Combine(later, "Meerkat-9.0.0-win-x64.zip"));

        AssertRefused(Environment(Installed));
    }

    [Fact]
    public async Task AVersionWithoutAKey_InstallsNothingWithAdministratorRights()
    {
        await CheckAndDownload(_context);

        AssertRefused(new UpdateEnvironment(FakeReleaseFeed.Parse(Installed), IsSelfContained: false, _context.StagingDirectory));
    }

    [Fact]
    public void WithoutADownload_NothingIsWrittenOut()
    {
        AssertRefused(Environment(Installed));

        Directory.CreateDirectory(Path.Combine(_context.StagingDirectory, "not-a-version"));
        AssertRefused(Environment(Installed));
    }

    [Fact]
    public async Task ADownloadWithoutItsArchive_IsFetchedAgainWhereInstallingTakesAdministratorRights()
    {
        // As an earlier version of Meerkat left it behind: unpacked, with the archive deleted.
        await CheckAndDownload(_context);
        File.Delete(Path.Combine(Download, Archive));
        using var now = new UpdateTestContext(Installed, previousSession: _context, signingKeys: [_key.ExportSubjectPublicKeyInfoPem()]);
        now.Settings.Current.Updates.DownloadInBackground = false;
        now.Feed.Latest = Signed();
        now.Installer.NeedsAdministrator = true;

        await now.Service.CheckAsync(userInitiated: true);

        Assert.Equal(UpdateState.Available, now.Service.State);
    }

    [Fact]
    public async Task WhereNoAdministratorIsNeeded_TheArchiveIsNotKept()
    {
        _context.Installer.NeedsAdministrator = false;

        await CheckAndDownload(_context);

        Assert.Equal(UpdateState.Ready, _context.Service.State);
        Assert.False(File.Exists(Path.Combine(Download, Archive)));
    }

    private static ReleaseInfo Signed() =>
        FakeReleaseFeed.CreateRelease(Downloaded) with { SignatureUrl = "https://example.invalid/signature" };

    private static async Task CheckAndDownload(UpdateTestContext context)
    {
        await context.Service.CheckAsync(userInitiated: true);
        await context.Service.DownloadAsync();
        Assert.Equal(UpdateState.Ready, context.Service.State);
    }

    private static byte[] Zip(string content)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(archive.CreateEntry("Meerkat.exe").Open(), Encoding.ASCII))
        {
            writer.Write(content);
        }

        return stream.ToArray();
    }

    private UpdateEnvironment Environment(string installed) => new(
        FakeReleaseFeed.Parse(installed),
        IsSelfContained: false,
        _context.StagingDirectory,
        [_key.ExportSubjectPublicKeyInfoPem()]);

    private void AssertRefused(UpdateEnvironment environment)
    {
        Assert.Throws<InvalidDataException>(() => StagedUpdate.WriteVerifiedExecutable(environment, Incoming));

        // Not even for a moment does something stay that another program could pick up.
        Assert.Empty(Directory.GetFileSystemEntries(_programFolder));
    }
}

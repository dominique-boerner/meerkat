using System.IO;
using System.Security.Cryptography;
using Meerkat.App.Updates;

namespace Meerkat.Tests.App;

/// <summary>A version with a signing key installs only what was signed with it. The keys here are made up per run.</summary>
public sealed class UpdateSignatureTests : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly UpdateTestContext _context;

    public UpdateSignatureTests()
    {
        _context = new UpdateTestContext(signingKeys: [_key.ExportSubjectPublicKeyInfoPem()]);
        _context.Settings.Current.Updates.DownloadInBackground = false;
        _context.Feed.Latest = Signed();
        _context.Feed.SigningKey = _key;
    }

    public void Dispose()
    {
        _context.Dispose();
        _key.Dispose();
    }

    [Fact]
    public async Task ASignedRelease_IsDownloaded()
    {
        await CheckAndDownload(_context);

        Assert.Equal(UpdateState.Ready, _context.Service.State);
    }

    [Fact]
    public async Task AReleaseWithoutASignature_IsRefusedBeforeItIsDownloaded()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");

        await CheckAndDownload(_context);

        Assert.Equal(UpdateState.Failed, _context.Service.State);
        Assert.Contains("not signed", _context.Service.ErrorMessage);
        Assert.Equal(0, _context.Feed.Downloads);
    }

    [Fact]
    public async Task ASignatureOfAnotherKey_IsRefused()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        _context.Feed.SigningKey = other;

        await CheckAndDownload(_context);

        Assert.Equal(UpdateState.Failed, _context.Service.State);
        Assert.Contains("signature", _context.Service.ErrorMessage);
        Assert.Equal(0, _context.Feed.Downloads);
    }

    [Fact]
    public async Task ASignatureThatIsNone_IsRefused()
    {
        _context.Feed.PublishedSignature = "<html>not found</html>"u8.ToArray();

        await CheckAndDownload(_context);

        Assert.Equal(UpdateState.Failed, _context.Service.State);
        Assert.Equal(0, _context.Feed.Downloads);
    }

    [Fact]
    public async Task ADownloadWithoutACheckedSignature_IsNotReused()
    {
        using var earlier = new UpdateTestContext();
        earlier.Settings.Current.Updates.DownloadInBackground = false;
        earlier.Feed.Latest = Signed();
        await CheckAndDownload(earlier);
        using var now = new UpdateTestContext(previousSession: earlier, signingKeys: [_key.ExportSubjectPublicKeyInfoPem()]);
        now.Settings.Current.Updates.DownloadInBackground = false;
        now.Feed.Latest = Signed();

        await now.Service.CheckAsync(userInitiated: true);

        Assert.Equal(UpdateState.Available, now.Service.State);
    }

    [Theory]
    [InlineData("https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/", true)]
    [InlineData("https://example.com/", false)]
    public void TheSignature_IsTakenFromTheProjectsOwnReleasesOnly(string signatureSource, bool taken)
    {
        const string trusted = "https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/";
        var json = $$"""
            [ { "tag_name": "v1.1.0", "assets": [
                { "name": "Meerkat-1.1.0-win-x64.zip", "browser_download_url": "{{trusted}}Meerkat-1.1.0-win-x64.zip" },
                { "name": "SHA256SUMS.txt", "browser_download_url": "{{trusted}}SHA256SUMS.txt" },
                { "name": "SHA256SUMS.txt.sig", "browser_download_url": "{{signatureSource}}SHA256SUMS.txt.sig" } ] } ]
            """;

        var release = GitHubReleaseParser.SelectLatest(json, includePrerelease: false, selfContained: false);

        Assert.Equal(taken ? trusted + "SHA256SUMS.txt.sig" : null, release!.SignatureUrl);
    }

    [Fact]
    public void OneOfSeveralKeys_IsEnough()
    {
        using var next = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keys = UpdateSignature.ReadKeys($"A comment.\n{next.ExportSubjectPublicKeyInfoPem()}\n{_key.ExportSubjectPublicKeyInfoPem()}\n");
        var content = "checksums"u8.ToArray();
        var signature = _key.SignData(content, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        Assert.Equal(2, keys.Count);
        Assert.True(UpdateSignature.IsValid(keys, content, signature));
        Assert.False(UpdateSignature.IsValid(keys, "checksums!"u8.ToArray(), signature));
    }

    [Fact]
    public void TheKeysBuiltIn_ArePublicKeysThatCanBeRead()
    {
        using var stream = typeof(UpdateSignature).Assembly.GetManifestResourceStream("update-signing-keys.pem")!;
        var text = new StreamReader(stream).ReadToEnd();

        // A block that is mistyped would otherwise switch the check off without anybody noticing.
        var keys = UpdateSignature.ReadBuiltInKeys();
        Assert.Equal(text.Split("-----BEGIN").Length - 1, keys.Count);
        Assert.All(keys, publicKey =>
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKey);
        });
    }

    private static ReleaseInfo Signed() =>
        FakeReleaseFeed.CreateRelease("1.1.0") with { SignatureUrl = "https://example.invalid/signature" };

    private static async Task CheckAndDownload(UpdateTestContext context)
    {
        await context.Service.CheckAsync(userInitiated: true);
        await context.Service.DownloadAsync();
    }
}

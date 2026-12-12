using System.IO.Compression;
using System.Security.Cryptography;
using Meerkat.App.Plugins;
using Meerkat.Platform.Plugins;

namespace Meerkat.Tests.App;

/// <summary>What Meerkat reads from the code of a plugin, from a zip in memory and from a folder.</summary>
public sealed class PluginFindingsTests : IDisposable
{
    private const string Sample = "Meerkat.Plugins.Sample";

    private readonly TemporaryDirectory _root = new();

    public void Dispose() => _root.Dispose();

    // The zip is read in memory, as the installer does it before anything is unpacked.
    [Fact]
    public void AZip_IsReadWithoutUnpackingIt()
    {
        var sample = SampleFolder();
        var zip = SampleZip();
        var found = PluginFindings.ReadZip(zip, Sample, long.MaxValue);

        Assert.True(found.WasRead);
        Assert.Contains("Meerkat.Plugins.Sample.dll", found.Assemblies);
        Assert.Equal(found.Found.Select(finding => finding.Kind.Id), PluginFindings.ReadFolder(sample, Sample).Found.Select(finding => finding.Kind.Id));
        Assert.False(PluginFindings.ReadZip(zip, Sample, maxBytes: 100).WasRead);
        Assert.False(PluginFindings.ReadZip([1, 2, 3], Sample, long.MaxValue).WasRead);
        Assert.False(PluginFindings.ReadZip(zip, "Another.Plugin", long.MaxValue).WasRead);
    }

    // What the installer fetched is looked into and held in memory; the disk is only written to by Stage.
    [Fact]
    public async Task TheInstaller_LooksIntoWhatItFetched_BeforeAnythingIsUnpacked()
    {
        var zip = SampleZip();
        var waiting = Path.Combine(_root.Path, "waiting");
        var installer = new PluginInstaller(new Downloads(zip), waiting, pluginsDirectory: Path.GetDirectoryName(SampleFolder()));
        var plugin = new PluginDescription(Sample, "Sample", "Meerkat", "Shows how a plugin is built.", new Uri("https://example.org/sample"), ["windows"], 2)
        {
            Version = "1.0.0",
            Download = new PluginDownload(new Uri("https://example.org/sample.zip"), Convert.ToHexStringLower(SHA256.HashData(zip))),
        };

        var fetched = await installer.FetchAsync(plugin, null, CancellationToken.None);

        Assert.True(fetched.Found.WasRead);
        Assert.False(Directory.Exists(waiting));
        Assert.Empty(installer.Staged());

        installer.Stage(fetched);

        Assert.Equal([Sample], installer.Staged());

        // The plugin that is installed says the same, as it is the same code.
        Assert.Equal(fetched.Found.Found.Select(finding => finding.Kind.Id), installer.InstalledFindings(Sample)!.Found.Select(finding => finding.Kind.Id));
        Assert.Null(installer.InstalledFindings("Not.Installed"));
        Assert.Null(new PluginInstaller(new Downloads(zip), waiting).InstalledFindings(Sample));
    }

    private static string SampleFolder() => Path.Combine(AppContext.BaseDirectory, "plugins", Sample);

    private static byte[] SampleZip()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in Directory.GetFiles(SampleFolder(), "*.dll"))
            {
                using var entry = archive.CreateEntry(Path.GetFileName(file)).Open();
                entry.Write(File.ReadAllBytes(file));
            }
        }

        return stream.ToArray();
    }

    private sealed class Downloads(byte[] content) : IPluginDownloadSource
    {
        public Task<byte[]> ReadAsync(Uri url, string? token, CancellationToken cancellationToken) => Task.FromResult(content);
    }
}

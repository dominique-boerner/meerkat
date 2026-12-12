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

    // What told Meerkat so is said by type, with members a reader knows, and apart for the libraries a plugin ships.
    [Fact]
    public void WhatWasFound_IsNamedByType_WithoutAccessorsAndConstructors()
    {
        var own = new AssemblyFacts("Acme", new Version(1, 0), new Dictionary<string, Version>(), new HashSet<string>
        {
            "System.Diagnostics.Process", "System.Diagnostics.Process..ctor", "System.Diagnostics.Process.Start",
            "System.Diagnostics.Process.get_ExitCode", "System.Diagnostics.Process.add_Exited", "System.Diagnostics.Process.Kill",
            "System.Diagnostics.Process.WaitForExitAsync", "System.Diagnostics.ProcessStartInfo", "System.Diagnostics.ProcessStartInfo.set_FileName",
        }, new HashSet<string>());
        var library = new AssemblyFacts("Lib", new Version(1, 0), new Dictionary<string, Version>(), new HashSet<string>
        {
            "System.Runtime.Loader.AssemblyLoadContext", "System.Runtime.Loader.AssemblyLoadContext.LoadFromAssemblyPath",
        }, new HashSet<string>());

        var found = PluginAbilities.Of(PluginFindings.Of("Acme", new Dictionary<string, AssemblyFacts> { ["Acme.dll"] = own, ["Lib.dll"] = library }));

        // The type the ability rests on, three of its members, and the rest as a number; where it was found is its own word.
        var programs = found.Single(ability => ability.Ability.Id == "programs");
        Assert.Equal(new AbilitySource("Plugin", "Process", " · Kill, Start, WaitForExitAsync", " and 2 more · 1 more type"), Assert.Single(programs.Sources));
        Assert.Equal("Process · Kill, Start, WaitForExitAsync and 2 more · 1 more type", programs.Evidence);
        Assert.Contains("System.Diagnostics.ProcessStartInfo · set_FileName", programs.Full, StringComparison.Ordinal);

        var loads = found.Single(ability => ability.Ability.Id == "loads-code");
        Assert.Equal(new AbilitySource("Library", "AssemblyLoadContext", " · LoadFromAssemblyPath", " · in Lib.dll"), Assert.Single(loads.Sources));
    }

    // The store of secrets is one for all of Meerkat, so who is handed it can read more than its own.
    [Fact]
    public void ThePluginThatIsHandedTheSecretStore_IsSaidToReadEverySecret_NotTheAccounts()
    {
        var own = new AssemblyFacts("Acme", new Version(1, 0), new Dictionary<string, Version>(), new HashSet<string>
        {
            "Meerkat.Abstractions.IWidgetSecretStore", "Meerkat.Abstractions.IWidgetSecretStore.Read",
        }, new HashSet<string>());

        var found = PluginAbilities.Of(PluginFindings.Of("Acme", new Dictionary<string, AssemblyFacts> { ["Acme.dll"] = own }));

        var ability = Assert.Single(found);
        Assert.Equal(("Reads all secrets", true), (ability.Ability.Chip, ability.Ability.IsSensitive));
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

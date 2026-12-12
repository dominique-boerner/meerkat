using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Xml.Linq;
using Meerkat.PluginCheck;
using Meerkat.Platform.Plugins;
using Meerkat.Registry;

namespace Meerkat.Tests.PluginCheck;

/// <summary>The check of a download an entry of the registry names, with the sample plugin and zips made for the purpose.</summary>
public sealed class PluginCheckerTests
{
    private const string Id = "Meerkat.Plugins.Sample";
    private const string Url = "https://github.com/dominique-boerner/meerkat/releases/download/sample-v1.0.0/Meerkat.Plugins.Sample.zip";

    private static readonly XNamespace Ns = PluginRegistry.Namespace;

    // Built with the tests and copied beside them, as Meerkat finds a plugin.
    private static readonly string SampleFolder = Path.Combine(AppContext.BaseDirectory, "plugins", Id);

    private readonly FakeSources _sources = new();

    private static byte[] Assembly => File.ReadAllBytes(Path.Combine(SampleFolder, Id + ".dll"));

    private static byte[] Description => File.ReadAllBytes(Path.Combine(SampleFolder, Id + ".xml"));

    [Fact]
    public async Task TheSamplePlugin_HasNothingAgainstIt_AndIsDescribed()
    {
        var report = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Description)));

        Assert.True(report.Passed, report.ToMarkdown());
        Assert.Equal(["Download", "Content", "What it can do", "Where it is from"], report.Steps.Select(step => step.Title));
        var text = report.ToMarkdown();
        Assert.Contains("## Meerkat.Plugins.Sample 1.0.0", text, StringComparison.Ordinal);
        Assert.Contains("Built against Meerkat.Abstractions", text, StringComparison.Ordinal);
        Assert.Contains("No native libraries", text, StringComparison.Ordinal);
        Assert.Contains("the release `sample-v1.0.0`", text, StringComparison.Ordinal);

        // The sample asks how much of a drive is free.
        Assert.Contains("**Reads or writes files:** `System.IO.DriveInfo", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Uses the network", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileWithAnotherChecksum_IsNotLookedInto()
    {
        var zip = Zip((Id + ".dll", Assembly), (Id + ".xml", Description));

        var report = await CheckAsync(zip, sha256: new string('0', 64));

        var step = Assert.Single(report.Steps);
        Assert.Contains("the file has `" + Convert.ToHexStringLower(SHA256.HashData(zip)), Assert.Single(step.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADownloadThatCannotBeFetched_IsAProblem()
    {
        _sources.DownloadFailure = new HttpRequestException("404 (Not Found)");

        var report = await CheckAsync(Zip());

        Assert.Contains("404", Assert.Single(Assert.Single(report.Steps).Problems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AZipWithoutTheAssemblyOrItsDescription_IsAProblem()
    {
        var report = await CheckAsync(Zip(("bin/" + Id + ".dll", Assembly), ("bin/" + Id + ".xml", Description)));

        var problems = Step(report, "Content").Problems;
        Assert.Contains(problems, problem => problem.Contains($"no `{Id}.dll` at its top", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Contains($"no `{Id}.xml` at its top", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFileOfTheNameThatIsNoAssembly_IsAProblem()
    {
        var report = await CheckAsync(Zip((Id + ".dll", "not an assembly"u8.ToArray()), (Id + ".xml", Description)));

        Assert.Contains(Step(report, "Content").Problems, problem => problem.Contains("is no assembly of .NET", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Meerkat.Abstractions.dll")]
    [InlineData("lib/Meerkat.Ssh.dll")]
    public async Task ContractsThatArePackedIn_AreAProblem(string packed)
    {
        var report = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Description), (packed, Assembly)));

        Assert.Contains(Step(report, "Content").Problems, problem => problem.StartsWith($"`{packed}` is in the zip", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnEntryThatSaysAnotherVersionThanTheAssembly_IsAProblem()
    {
        var report = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Description)), version: "1.4.0");

        var problems = Step(report, "Content").Problems;
        Assert.Contains(problems, problem => problem.Contains("states the version 1.0.0, the entry says `Version` is `1.4.0`", StringComparison.Ordinal));

        // The file in the zip is the entry of the sample, which says 1.0.0 as well.
        Assert.Contains(problems, problem => problem.Contains("in the zip says `Version` is `1.0.0`, the entry says `1.4.0`", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADescriptionWithoutAVersion_IsInOrder_AndOneOfAnotherIdIsNot()
    {
        var withoutVersion = new XDocument(new XElement(Ns + "Plugin", new XElement(Ns + "Id", Id), new XElement(Ns + "Contracts", "2")));
        var ofAnother = new XDocument(new XElement(Ns + "Plugin", new XElement(Ns + "Id", "Acme.Other"), new XElement(Ns + "Contracts", "2")));

        var fine = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Bytes(withoutVersion))));
        var wrong = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Bytes(ofAnother))));

        Assert.True(fine.Passed, fine.ToMarkdown());
        Assert.Contains("says `Id` is `Acme.Other`", Assert.Single(Step(wrong, "Content").Problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3, 0, "the entry says `Contracts` is 3")]
    [InlineData(2, 0, "no Meerkat can load it yet")]
    public async Task ContractsThatDoNotFit_AreAProblem(int named, int offeredMinor, string expected)
    {
        // The sample is built against the contracts of this repository, 2.x.
        var offered = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase) { ["Meerkat.Abstractions"] = new Version(2, offeredMinor), ["Meerkat.Ssh"] = new Version(2, offeredMinor) };
        var built = PluginChecker.OfferedHere["Meerkat.Abstractions"];
        Assert.True(built is { Major: 2, Minor: > 0 }, "The test expects contracts 2.x with x above 0.");

        var report = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Description)), contracts: named, offered: offered);

        Assert.Contains(Step(report, "Content").Problems, problem => problem.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public async Task NativeLibraries_AreListedWithTheirSystem()
    {
        var report = await CheckAsync(Zip(
            (Id + ".dll", Assembly),
            (Id + ".xml", Description),
            ("runtimes/linux-x64/native/libusb.so", [1, 2, 3]),
            ("runtimes/osx-arm64/native/libusb.dylib", [1, 2, 3]),
            ("usb.dll", [1, 2, 3])));

        var findings = string.Join("\n", Step(report, "Content").Findings);
        Assert.True(report.Passed, report.ToMarkdown());
        Assert.Contains("`runtimes/linux-x64/native/libusb.so` (linux, linux-x64)", findings, StringComparison.Ordinal);
        Assert.Contains("`runtimes/osx-arm64/native/libusb.dylib` (macos, osx-arm64)", findings, StringComparison.Ordinal);
        Assert.Contains("`usb.dll` (windows)", findings, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://example.com/Meerkat.Plugins.Sample.zip")]
    [InlineData("https://github.com/somebody-else/meerkat/releases/download/sample-v1.0.0/Meerkat.Plugins.Sample.zip")]
    [InlineData("https://github.com/dominique-boerner/meerkat/raw/main/Meerkat.Plugins.Sample.zip")]
    public async Task ADownloadThatIsNoReleaseOfTheRepository_IsAProblem(string url)
    {
        var report = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Description)), url: url);

        Assert.Contains("no file of a release of `dominique-boerner/meerkat`", Assert.Single(Step(report, "Where it is from").Problems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReleaseWithoutItsTag_IsAProblem_AndARepositoryElsewhereToo()
    {
        _sources.Tags.Clear();
        var withoutTag = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Description)));
        var elsewhere = await CheckAsync(Zip((Id + ".dll", Assembly), (Id + ".xml", Description)), repository: "https://gitlab.com/acme/plugin");

        Assert.Contains("has no tag `sample-v1.0.0`", Assert.Single(Step(withoutTag, "Where it is from").Problems), StringComparison.Ordinal);
        Assert.Contains("is not one on github.com", Assert.Single(Step(elsewhere, "Where it is from").Problems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEntryWithoutADownload_HasNothingToLookAt()
    {
        var entry = Entry(Url, new string('0', 64));
        entry.Element.Element(Ns + "Download")!.Remove();

        var report = await new PluginChecker(_sources).CheckAsync(entry, CancellationToken.None);

        Assert.True(report.Passed);
        Assert.Equal(0, _sources.Downloads);
    }

    [Theory]
    [InlineData("../outside.dll")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/evil.dll")]
    public async Task AZipThatNamesAFileOutsideTheFolder_IsNotUnpacked(string name)
    {
        var report = await CheckAsync(Zip((name, [1])));

        Assert.Contains("outside the folder of the plugin", Assert.Single(Step(report, "Content").Problems), StringComparison.Ordinal);
    }

    [Fact]
    public void AFileThatIsNoAssembly_HasNoFacts_AndAnAssemblySaysWhatItRefersTo()
    {
        Assert.Null(AssemblyInspection.Read([1, 2, 3]));

        var facts = AssemblyInspection.Read(Assembly)!;

        Assert.Equal(Id, facts.Name);
        Assert.Contains("Meerkat.Abstractions", facts.References.Keys);
        Assert.Contains("Meerkat.Abstractions.IOverlayWidget", facts.Calls);
    }

    // What the user wrote is said by its name, and not only as files that are read.
    [Fact]
    public void WhatAPluginAsksMeerkatForOfTheUser_IsNamedForWhatItIs()
    {
        var step = PluginChecker.DescribeCapabilities("Acme.Plugin", new Dictionary<string, AssemblyFacts>
        {
            ["Acme.Plugin.dll"] = Facts(
                "Meerkat.Abstractions.IMeerkatApp.get_Notes",
                "Meerkat.Abstractions.Notes.IMeerkatNotes.SearchNotes",
                "Meerkat.Abstractions.Notes.NoteContext.get_FilePath",
                "Meerkat.Abstractions.Notes.IMeerkatNotes.CreateNote",
                "Meerkat.Abstractions.IMeerkatReports.All",
                "System.IO.File.ReadAllTextAsync"),
            ["Acme.Library.dll"] = Facts("Meerkat.Abstractions.Notes.IMeerkatNotes.get_NoteMenu"),
        });

        Assert.Contains("**Reads the notes:** `Meerkat.Abstractions.Notes.IMeerkatNotes.SearchNotes`, `Meerkat.Abstractions.Notes.NoteContext.get_FilePath`", step.Findings);
        Assert.Contains("**Writes notes:** `Meerkat.Abstractions.Notes.IMeerkatNotes.CreateNote`", step.Findings);
        Assert.Contains("**Adds to the menu of a note:** a library it brings does: `Acme.Library.dll`", step.Findings);
        Assert.Contains("**Reads what the widgets report:** `Meerkat.Abstractions.IMeerkatReports.All`", step.Findings);
        Assert.Contains("**Reads or writes files:** `System.IO.File.ReadAllTextAsync`", step.Findings);
        Assert.DoesNotContain(step.Findings, finding => finding.StartsWith("**Adds actions", StringComparison.Ordinal));
    }

    // A plugin that only adds an entry to the menu of a note neither reads nor writes the notes.
    [Fact]
    public void APluginThatOnlyAddsToTheMenuOfANote_IsNotSaidToReadTheNotes()
    {
        var step = PluginChecker.DescribeCapabilities("Acme.Plugin", new Dictionary<string, AssemblyFacts>
        {
            ["Acme.Plugin.dll"] = Facts("Meerkat.Abstractions.Notes.IMeerkatNotes.get_NoteMenu", "Meerkat.Abstractions.Notes.NoteContext.get_Title"),
        });

        Assert.Contains("**Adds to the menu of a note:** `Meerkat.Abstractions.Notes.IMeerkatNotes.get_NoteMenu`", step.Findings);
        Assert.DoesNotContain(step.Findings, finding => finding.Contains("the notes:", StringComparison.Ordinal) || finding.StartsWith("**Writes", StringComparison.Ordinal));
    }

    private static AssemblyFacts Facts(params string[] calls) =>
        new("Acme", new Version(1, 0), new Dictionary<string, Version>(), new HashSet<string>(calls, StringComparer.Ordinal), new HashSet<string>());

    private static CheckStep Step(PluginReport report, string title) => report.Steps.Single(step => step.Title == title);

    private Task<PluginReport> CheckAsync(
        byte[] zip,
        string? sha256 = null,
        string url = Url,
        string version = "1.0.0",
        int contracts = 2,
        string repository = "https://github.com/dominique-boerner/meerkat/tree/main/samples/Meerkat.Plugins.Sample",
        IReadOnlyDictionary<string, Version>? offered = null)
    {
        _sources.Zip = zip;
        var entry = Entry(url, sha256 ?? Convert.ToHexStringLower(SHA256.HashData(zip)), version, contracts, repository);
        return new PluginChecker(_sources, offered).CheckAsync(entry, CancellationToken.None);
    }

    private static RegistryEntry Entry(string url, string sha256, string version = "1.0.0", int contracts = 2, string repository = "https://github.com/dominique-boerner/meerkat") => new(
        Id,
        new XElement(
            Ns + "Plugin",
            new XElement(Ns + "Id", Id),
            new XElement(Ns + "Repository", repository),
            new XElement(Ns + "Platforms", new XElement(Ns + "Platform", "windows"), new XElement(Ns + "Platform", "linux")),
            new XElement(Ns + "Contracts", contracts),
            new XElement(Ns + "Version", version),
            new XElement(Ns + "Download", new XElement(Ns + "Url", url), new XElement(Ns + "Sha256", sha256))));

    private static byte[] Bytes(XDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Zip(params (string Name, byte[] Content)[] files)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }

    private sealed class FakeSources : IPluginSources
    {
        public byte[] Zip { get; set; } = [];

        public Exception? DownloadFailure { get; set; }

        public int Downloads { get; private set; }

        public HashSet<string> Tags { get; } = ["dominique-boerner/meerkat@sample-v1.0.0"];

        public Task<byte[]> DownloadAsync(Uri url, int maxBytes, CancellationToken cancellationToken)
        {
            Downloads++;
            return DownloadFailure is null ? Task.FromResult(Zip) : Task.FromException<byte[]>(DownloadFailure);
        }

        public Task<bool> TagExistsAsync(string owner, string repository, string tag, CancellationToken cancellationToken) =>
            Task.FromResult(Tags.Contains($"{owner}/{repository}@{tag}"));
    }
}

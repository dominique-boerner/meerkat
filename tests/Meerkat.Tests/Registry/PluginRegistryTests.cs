using System.IO;
using System.Xml.Linq;
using Meerkat.Abstractions;
using Meerkat.Registry;

namespace Meerkat.Tests.Registry;

public sealed class PluginRegistryTests : IDisposable
{
    private const string Sample = "Meerkat.Plugins.Sample";

    private static readonly string Root = FindRoot();

    private readonly TemporaryDirectory _registry = new();

    public PluginRegistryTests()
    {
        Directory.CreateDirectory(_registry.File(PluginRegistry.EntriesFolder));
        File.Copy(Path.Combine(Root, "registry", PluginRegistry.SchemaFile), _registry.File(PluginRegistry.SchemaFile));
    }

    public void Dispose() => _registry.Dispose();

    [Fact]
    public void RegistryOfThisRepository_IsInOrder()
    {
        var content = PluginRegistry.Read(Path.Combine(Root, "registry"));

        Assert.Empty(content.Problems);
        Assert.NotEmpty(content.Entries);
    }

    [Fact]
    public void SamplePlugin_IsListedWithTheContractsItIsBuiltAgainst()
    {
        var content = PluginRegistry.Read(Path.Combine(Root, "registry"));

        var sample = Assert.Single(content.Entries, entry => entry.Id == Sample);
        var contracts = typeof(IOverlayWidget).Assembly.GetName().Version!.Major;
        Assert.Equal(contracts.ToString(System.Globalization.CultureInfo.InvariantCulture), sample.Element.Element(PluginRegistry.Namespace + "Contracts")!.Value);

        // The plugin is installed into a folder of that name, so it is the name of the project.
        Assert.True(File.Exists(Path.Combine(Root, "samples", Sample, Sample + ".csproj")));
    }

    [Fact]
    public void Entry_IsRead()
    {
        Write("Acme.Deploys", Entry("Acme.Deploys"));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Problems);
        var entry = Assert.Single(content.Entries);
        Assert.Equal("Acme.Deploys", entry.Id);
        Assert.Equal("Deploys", entry.Element.Element(PluginRegistry.Namespace + "Name")!.Value);
    }

    [Theory]
    [InlineData("<Platform>windows</Platform><Platform>linux</Platform>")]
    [InlineData("<Platform>linux</Platform>")]
    [InlineData("<Platform>windows</Platform>")]
    public void Platforms_AreOneOrBothOfTheTwo(string platforms)
    {
        Write("Acme.Deploys", Entry("Acme.Deploys", platforms: platforms));

        Assert.Empty(PluginRegistry.Read(_registry.Path).Problems);
    }

    [Theory]
    [InlineData("", "Platforms")]
    [InlineData("<Platform>freebsd</Platform>", "Platform")]
    [InlineData("<Platform>Linux</Platform>", "Platform")]
    [InlineData("<Platform>linux</Platform><Platform>linux</Platform>", "Platform")]
    public void Platforms_ThatSayNothingOrSomethingElse_AreRefused(string platforms, string named)
    {
        Write("Acme.Deploys", Entry("Acme.Deploys", platforms: platforms));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Entries);
        Assert.Contains(content.Problems, problem => problem.StartsWith("plugins/Acme.Deploys.xml: ", StringComparison.Ordinal) && problem.Contains(named, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<Contracts>2</Contracts>", "<Contracts>2.0</Contracts>")]
    [InlineData("<Contracts>2</Contracts>", "<Contracts>0</Contracts>")]
    [InlineData("<Contracts>2</Contracts>", "")]
    [InlineData("<Name>Deploys</Name>", "<Name> </Name>")]
    [InlineData("<Name>Deploys</Name>", "<Name>Deploys\nand more</Name>")]
    [InlineData("https://example.org/acme/deploys", "http://example.org/acme/deploys")]
    [InlineData("https://example.org/acme/deploys", "javascript:alert(1)")]
    [InlineData("<Id>Acme.Deploys</Id>", "<Id>Acme/Deploys</Id>")]
    [InlineData("<Id>Acme.Deploys</Id>", "<Id>../Acme.Deploys</Id>")]
    [InlineData("</Plugin>", "<Installer>https://example.org/acme.msi</Installer></Plugin>")]
    public void Entry_ThatDoesNotKeepToTheForm_IsRefused(string good, string bad)
    {
        var entry = Entry("Acme.Deploys");
        Assert.Contains(good, entry, StringComparison.Ordinal);
        Write("Acme.Deploys", entry.Replace(good, bad, StringComparison.Ordinal));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Entries);
        Assert.NotEmpty(content.Problems);
        Assert.All(content.Problems, problem => Assert.StartsWith("plugins/Acme.Deploys.xml: ", problem, StringComparison.Ordinal));
    }

    [Fact]
    public void Problem_NamesTheLine()
    {
        Write("Acme.Deploys", Entry("Acme.Deploys").Replace("<Contracts>2</Contracts>", "<Contracts>two</Contracts>", StringComparison.Ordinal));

        var problem = Assert.Single(PluginRegistry.Read(_registry.Path).Problems);

        Assert.StartsWith("plugins/Acme.Deploys.xml: line 10: ", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void File_HasToBeNamedLikeItsId()
    {
        Write("Deploys", Entry("Acme.Deploys"));
        Write("acme.other", Entry("Acme.Other"));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Entries);
        Assert.Equal(
            [
                "plugins/Deploys.xml: the file has to be named like its Id, \"Acme.Deploys.xml\".",
                "plugins/acme.other.xml: the file has to be named like its Id, \"Acme.Other.xml\".",
            ],
            content.Problems);
    }

    [Fact]
    public void WhatIsNoEntry_IsNamed()
    {
        File.WriteAllText(Path.Combine(_registry.Path, PluginRegistry.EntriesFolder, "notes.txt"), "not an entry");
        Write("Broken", "<Plugin");
        Write("List", $"<Plugins xmlns=\"{PluginRegistry.Namespace}\" />");
        Write("Other", "<Plugin><Id>Other</Id></Plugin>");

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Entries);
        Assert.Contains(content.Problems, problem => problem.StartsWith("plugins/notes.txt: only entries belong here", StringComparison.Ordinal));
        Assert.Contains(content.Problems, problem => problem.StartsWith("plugins/Broken.xml: is not XML that can be read", StringComparison.Ordinal));
        Assert.Contains(content.Problems, problem => problem.StartsWith("plugins/List.xml: the outermost element has to be <Plugin>", StringComparison.Ordinal));
        Assert.Contains(content.Problems, problem => problem.StartsWith("plugins/Other.xml: the outermost element has to be <Plugin>", StringComparison.Ordinal));
    }

    [Fact]
    public void Entry_MayNotBringADocumentType()
    {
        // Such a file could have the reader fetch something, or grow without end while it is read.
        Write("Acme.Deploys", "<!DOCTYPE Plugin [<!ENTITY more SYSTEM \"file:///etc/passwd\">]>\n" + Entry("Acme.Deploys").Replace("Deploys</Name>", "&more;</Name>", StringComparison.Ordinal));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Entries);
        Assert.StartsWith("plugins/Acme.Deploys.xml: is not XML that can be read", Assert.Single(content.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public void FolderWithoutEntries_IsSaidSo()
    {
        Directory.Delete(_registry.File(PluginRegistry.EntriesFolder));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.StartsWith("plugins: there is no such folder", Assert.Single(content.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public void List_HoldsEveryEntryByItsId_WithoutTheCommentsOfItsFile()
    {
        Write("beta.Tool", Entry("beta.Tool"));
        Write("Acme.Deploys", Entry("Acme.Deploys").Replace("<Name>", "<!-- mine --><Name>", StringComparison.Ordinal));
        Write("Zeta", Entry("Zeta"));
        var content = PluginRegistry.Read(_registry.Path);
        Assert.Empty(content.Problems);

        using var target = new TemporaryDirectory();
        PluginRegistry.Publish(_registry.Path, content.Entries, target.Path);

        var text = File.ReadAllText(target.File(PluginRegistry.ListFile));
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Plugins xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\">\n  <Plugin>\n    <Id>Acme.Deploys</Id>\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("mine", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', text);

        var list = XDocument.Parse(text);
        Assert.Equal(["Acme.Deploys", "beta.Tool", "Zeta"], list.Root!.Elements().Select(plugin => plugin.Element(PluginRegistry.Namespace + "Id")!.Value));

        // What is published keeps to the schema that is published next to it.
        var schemas = PluginRegistry.LoadSchema(target.File(PluginRegistry.SchemaFile));
        Assert.Empty(PluginRegistry.Validate(list, schemas));
    }

    [Fact]
    public void List_OfTheSameEntries_IsTheSameBytes()
    {
        Write("Acme.Deploys", Entry("Acme.Deploys"));
        Write("Zeta", Entry("Zeta"));
        using var first = new TemporaryDirectory();
        using var second = new TemporaryDirectory();

        PluginRegistry.Publish(_registry.Path, PluginRegistry.Read(_registry.Path).Entries, first.Path);
        PluginRegistry.Publish(_registry.Path, PluginRegistry.Read(_registry.Path).Entries.Reverse(), second.Path);

        Assert.Equal(File.ReadAllBytes(first.File(PluginRegistry.ListFile)), File.ReadAllBytes(second.File(PluginRegistry.ListFile)));
    }

    [Fact]
    public void List_WithAnIdTwice_DoesNotKeepToTheSchema()
    {
        var entry = XElement.Parse(Entry("Acme.Deploys"));
        var list = PluginRegistry.BuildList([new RegistryEntry("Acme.Deploys", entry), new RegistryEntry("Acme.Deploys", entry)]);

        var schemas = PluginRegistry.LoadSchema(_registry.File(PluginRegistry.SchemaFile));

        Assert.NotEmpty(PluginRegistry.Validate(list, schemas));
    }

    private void Write(string fileName, string text) =>
        File.WriteAllText(Path.Combine(_registry.Path, PluginRegistry.EntriesFolder, fileName + ".xml"), text);

    private const string Hash = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    [Theory]
    [InlineData("<Version>1.0.0</Version>")]
    [InlineData("<Version>2.1</Version>")]
    [InlineData("<Version>1.4.0-preview.2</Version>")]
    [InlineData("<Download><Url>https://example.org/acme/deploys/releases/1.0.0/Acme.Deploys.zip</Url><Sha256>" + Hash + "</Sha256></Download>")]
    [InlineData("<Version>1.0.0</Version><Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>" + Hash + "</Sha256></Download>")]
    public void Entry_MayNameItsVersion_AndWhatToFetchToInstallIt(string more)
    {
        Write("Acme.Deploys", Entry("Acme.Deploys").Replace("</Plugin>", more + "</Plugin>", StringComparison.Ordinal));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Problems);
        Assert.Single(content.Entries);
    }

    [Theory]
    // A version is numbers.
    [InlineData("<Version>latest</Version>")]
    [InlineData("<Version>1</Version>")]
    // What is fetched comes over https, is a zip, and is named with all of its SHA-256 in lower case.
    [InlineData("<Download><Url>http://example.org/Acme.Deploys.zip</Url><Sha256>" + Hash + "</Sha256></Download>")]
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.exe</Url><Sha256>" + Hash + "</Sha256></Download>")]
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.zip</Url></Download>")]
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>9f86d081</Sha256></Download>")]
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08</Sha256></Download>")]
    [InlineData("<Download><Sha256>" + Hash + "</Sha256></Download>")]
    // In this order, after the contracts.
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>" + Hash + "</Sha256></Download><Version>1.0.0</Version>")]
    public void VersionAndDownload_ThatDoNotKeepToTheForm_AreRefused(string more)
    {
        Write("Acme.Deploys", Entry("Acme.Deploys").Replace("</Plugin>", more + "</Plugin>", StringComparison.Ordinal));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Entries);
        Assert.NotEmpty(content.Problems);
    }

    private const string Declared = "<Capabilities><Capability Id=\"programs\">Runs kubectl to list the pods.</Capability><Capability Id=\"network\">Asks the cluster which version runs.</Capability></Capabilities>";

    [Theory]
    [InlineData(Declared)]
    [InlineData("<Capabilities />")]
    [InlineData("<Version>1.0.0</Version><Capabilities><Capability Id=\"native-code\">Asks Windows for the free space of a drive.</Capability></Capabilities>")]
    public void Entry_MayDeclareWhatThePluginCanDo(string more)
    {
        Write("Acme.Deploys", Entry("Acme.Deploys").Replace("</Plugin>", more + "</Plugin>", StringComparison.Ordinal));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Problems);
        Assert.Single(content.Entries);
    }

    [Theory]
    // An ability is named by an id Meerkat has, once, and with a sentence on one line.
    [InlineData("<Capabilities><Capability Id=\"teleport\">Beams the pods up.</Capability></Capabilities>")]
    [InlineData("<Capabilities><Capability Id=\"Programs\">Runs kubectl.</Capability></Capabilities>")]
    [InlineData("<Capabilities><Capability Id=\"programs\">Runs kubectl.</Capability><Capability Id=\"programs\">Runs helm.</Capability></Capabilities>")]
    [InlineData("<Capabilities><Capability>Runs kubectl.</Capability></Capabilities>")]
    [InlineData("<Capabilities><Capability Id=\"programs\" /></Capabilities>")]
    [InlineData("<Capabilities><Capability Id=\"programs\">Runs kubectl\nto list the pods.</Capability></Capabilities>")]
    // At the end, after what is fetched.
    [InlineData(Declared + "<Version>1.0.0</Version>")]
    public void Capabilities_ThatDoNotKeepToTheForm_AreRefused(string more)
    {
        Write("Acme.Deploys", Entry("Acme.Deploys").Replace("</Plugin>", more + "</Plugin>", StringComparison.Ordinal));

        var content = PluginRegistry.Read(_registry.Path);

        Assert.Empty(content.Entries);
        Assert.NotEmpty(content.Problems);
    }

    // The id of an ability is an attribute, and the list says what the entry says.
    [Fact]
    public void List_KeepsWhatAnEntryDeclares_AndAnAbilityTwiceDoesNotKeepToTheSchema()
    {
        Write("Acme.Deploys", Entry("Acme.Deploys").Replace("</Plugin>", "<!-- what for -->" + Declared + "</Plugin>", StringComparison.Ordinal));
        var content = PluginRegistry.Read(_registry.Path);
        Assert.Empty(content.Problems);

        using var target = new TemporaryDirectory();
        PluginRegistry.Publish(_registry.Path, content.Entries, target.Path);

        var text = File.ReadAllText(target.File(PluginRegistry.ListFile));
        Assert.Contains("    <Capabilities>\n      <Capability Id=\"programs\">Runs kubectl to list the pods.</Capability>\n      <Capability Id=\"network\">Asks the cluster which version runs.</Capability>\n    </Capabilities>\n", text, StringComparison.Ordinal);
        Assert.Equal(1, text.Split("xmlns").Length - 1);
        var schemas = PluginRegistry.LoadSchema(target.File(PluginRegistry.SchemaFile));
        var list = XDocument.Parse(text);
        Assert.Empty(PluginRegistry.Validate(list, schemas));

        var capabilities = list.Root!.Element(PluginRegistry.Namespace + "Plugin")!.Element(PluginRegistry.Namespace + "Capabilities")!;
        capabilities.Add(new XElement(capabilities.Elements().First()));
        Assert.NotEmpty(PluginRegistry.Validate(list, schemas));
    }

    private static string Entry(string id, string platforms = "<Platform>windows</Platform><Platform>linux</Platform>") =>
        $"""
        <Plugin xmlns="{PluginRegistry.Namespace}">
          <Id>{id}</Id>
          <Name>Deploys</Name>
          <Author>Acme</Author>
          <Description>Says which version runs where.</Description>
          <Repository>https://example.org/acme/deploys</Repository>
          <Platforms>
            {platforms}
          </Platforms>
          <Contracts>2</Contracts>
        </Plugin>
        """;

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Meerkat.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The tests do not run from within the repository.");
    }
}

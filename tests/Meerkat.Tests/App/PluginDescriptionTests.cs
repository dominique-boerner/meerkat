using System.IO;
using System.Xml.Linq;
using Meerkat.App.Plugins;
using Meerkat.Platform.Plugins;

namespace Meerkat.Tests.App;

public sealed class PluginDescriptionTests : IDisposable
{
    private const string Open = "<Plugin xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\">";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "meerkat-description-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Folder_HoldsWhatThePluginSaysAboutItself()
    {
        var folder = Install(
            "Acme.Deploys",
            Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says which\n   version runs where.</Description>" +
            "<Repository>https://example.org/acme/deploys</Repository><Platforms><Platform>windows</Platform><Platform>linux</Platform></Platforms>" +
            "<Contracts>2</Contracts><Later>not known yet</Later></Plugin>");

        var description = PluginDescription.ReadFrom(folder);

        Assert.NotNull(description);
        Assert.Equal("Acme.Deploys", description.Id);
        Assert.Equal("Deploys", description.Name);
        Assert.Equal("Acme", description.Author);
        Assert.Equal("Says which version runs where.", description.Description);
        Assert.Equal(new Uri("https://example.org/acme/deploys"), description.Repository);
        Assert.Equal(["windows", "linux"], description.Platforms);
        Assert.Equal(2, description.Contracts);

        // The same whether or not the folder is named with a separator at its end.
        Assert.Equal(description.Name, PluginDescription.ReadFrom(folder + Path.DirectorySeparatorChar)?.Name);
    }

    [Fact]
    public void WhatTheRegistryAsksForOnTop_MayBeLeftOut()
    {
        var folder = Install("Acme.Deploys", Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description></Plugin>");

        var description = PluginDescription.ReadFrom(folder);

        Assert.NotNull(description);
        Assert.Null(description.Repository);
        Assert.Empty(description.Platforms);
        Assert.Null(description.Contracts);
    }

    [Theory]
    [InlineData("http://example.org/acme")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("not a link")]
    public void Repository_IsAWebsiteOrNothing(string repository)
    {
        var folder = Install(
            "Acme.Deploys",
            Open + $"<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Repository>{repository}</Repository></Plugin>");

        Assert.Null(PluginDescription.ReadFrom(folder)?.Repository);
        Assert.NotNull(PluginDescription.ReadFrom(folder));
    }

    [Theory]
    // No file at all.
    [InlineData(null)]
    // Not XML.
    [InlineData("Deploys, by Acme")]
    // Something else than an entry.
    [InlineData("<Plugin><Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description></Plugin>")]
    // The description of another plugin.
    [InlineData(Open + "<Id>Acme.Other</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description></Plugin>")]
    // Nothing to call it by.
    [InlineData(Open + "<Id>Acme.Deploys</Id><Name>  </Name><Author>Acme</Author><Description>Says it.</Description></Plugin>")]
    [InlineData(Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Description>Says it.</Description></Plugin>")]
    // A document type, which could name files to fetch.
    [InlineData("<!DOCTYPE Plugin [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>" + Open + "<Id>Acme.Deploys</Id><Name>&x;</Name><Author>Acme</Author><Description>Says it.</Description></Plugin>")]
    public void WhatIsNotADescriptionOfThePlugin_IsNotUsed(string? content)
    {
        var folder = Install("Acme.Deploys", content);

        Assert.Null(PluginDescription.ReadFrom(folder));
    }

    [Fact]
    public void Catalog_KnowsWhatAPluginSaysAboutItself_EvenIfItCannotBeLoaded()
    {
        Install("Acme.Deploys", Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description></Plugin>");
        Install("Acme.Silent", null);

        var plugins = new PluginCatalog([_root]).Plugins;

        Assert.Equal(["Acme.Deploys", "Acme.Silent"], plugins.Select(plugin => plugin.Name));
        Assert.Equal("Deploys", plugins[0].Description?.Name);
        Assert.NotEmpty(plugins[0].Problems);
        Assert.Null(plugins[1].Description);
    }

    [Fact]
    public void TheSample_BringsItsEntryOfTheRegistry()
    {
        var plugin = Assert.Single(new PluginCatalog([Path.Combine(AppContext.BaseDirectory, "plugins")]).Plugins);

        Assert.NotNull(plugin.Description);
        Assert.Equal("Meerkat.Plugins.Sample", plugin.Description.Id);
        Assert.Equal("Disk", plugin.Description.Name);
        Assert.Equal("Dominique Börner", plugin.Description.Author);
        Assert.NotNull(plugin.Description.Repository);
        Assert.Equal(PluginContract.Offered[PluginContract.WidgetAssemblyName].Major, plugin.Description.Contracts);
    }

    [Fact]
    public void AnEntry_IsReadFromItsElement()
    {
        var element = XElement.Parse(Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Contracts>two</Contracts></Plugin>");

        var description = PluginDescription.Read(element);

        Assert.Equal("Deploys", description?.Name);
        Assert.Null(description?.Contracts);
        Assert.Equal("Acme.Deploys.xml", PluginDescription.FileName("Acme.Deploys"));
    }

    // What the author declares the plugin can do: left out, nothing is said; empty, the plugin is said to do none of it.
    [Fact]
    public void AnEntry_MayDeclareWhatThePluginCanDo()
    {
        const string start = Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description>";

        Assert.Null(PluginDescription.Read(XElement.Parse(start + "</Plugin>"))!.Capabilities);
        Assert.Empty(PluginDescription.Read(XElement.Parse(start + "<Capabilities /></Plugin>"))!.Capabilities!);

        var declared = PluginDescription.Read(XElement.Parse(
            start + "<Capabilities>" +
            "<Capability Id=\"files\">Reads\n      your kubeconfig.  </Capability>" +
            "<Capability Id=\"teleport\">Beams the pods up.</Capability>" +
            "<Capability Id=\"programs\">Runs kubectl to list the pods.</Capability>" +
            "<Capability Id=\"programs\">Runs something else.</Capability>" +
            "<Capability>Names nothing.</Capability>" +
            "<Capability Id=\"network\" />" +
            "</Capabilities></Plugin>"))!.Capabilities;

        // In the order Meerkat lists them, a line each; an id it does not know is left out, and of one that is named twice the first counts.
        Assert.Equal(
            [new DeclaredCapability("programs", "Runs kubectl to list the pods."), new DeclaredCapability("network", string.Empty), new DeclaredCapability("files", "Reads your kubeconfig.")],
            declared);
    }

    [Fact]
    public void Folder_HoldsWhatThePluginDeclares()
    {
        var directory = Install("Acme.Deploys", Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Capabilities><Capability Id=\"ssh\">Asks your servers which version runs.</Capability></Capabilities></Plugin>");

        Assert.Equal([new DeclaredCapability("ssh", "Asks your servers which version runs.")], PluginDescription.ReadFrom(directory)!.Capabilities);
    }

    [Fact]
    public void AnEntry_MayNameItsVersion_AndWhatToFetch()
    {
        const string hash = "9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08";
        var element = XElement.Parse(
            Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Version>1.4.0</Version>" +
            $"<Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>{hash}</Sha256></Download></Plugin>");

        var description = PluginDescription.Read(element);

        Assert.Equal("1.4.0", description?.Version);
        Assert.Equal(new PluginDownload(new Uri("https://example.org/Acme.Deploys.zip"), hash.ToLowerInvariant()), description?.Download);
    }

    [Theory]
    [InlineData("<Download><Url>http://example.org/Acme.Deploys.zip</Url><Sha256>9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08</Sha256></Download>")]
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>9f86d081</Sha256></Download>")]
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.zip</Url><Sha256>zf86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08</Sha256></Download>")]
    [InlineData("<Download><Url>https://example.org/Acme.Deploys.zip</Url></Download>")]
    [InlineData("")]
    public void WhatCannotBeChecked_IsNotFetched(string download)
    {
        var element = XElement.Parse(Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description>" + download + "</Plugin>");

        var description = PluginDescription.Read(element);

        Assert.NotNull(description);
        Assert.Null(description.Download);
        Assert.Null(description.Version);
    }

    private string Install(string id, string? description)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, id)).FullName;
        if (description is not null)
        {
            File.WriteAllText(Path.Combine(folder, id + ".xml"), description);
        }

        return folder;
    }
}

using System.IO;
using System.Net;
using System.Net.Http;
using Meerkat.Abstractions;
using Meerkat.App.Plugins;
using Meerkat.App.SettingsUi;
using Meerkat.Registry;

namespace Meerkat.Tests.App;

public sealed class PluginListTests
{
    private const string Namespace = "https://dominique-boerner.github.io/meerkat/registry/1";

    [Fact]
    public void List_IsRead()
    {
        var plugin = Assert.Single(PluginList.Parse(List(Entry("Acme.Deploys"))));

        Assert.Equal(
            new ListedPlugin("Acme.Deploys", "Deploys", "Acme", "Says which version runs where.", new Uri("https://example.org/acme/deploys"), ["windows", "linux"], 2) with { Platforms = plugin.Platforms },
            plugin);
        Assert.Equal(["windows", "linux"], plugin.Platforms);
    }

    [Fact]
    public void ListTheWebsitePublishes_IsWhatMeerkatReads()
    {
        // What tools/Registry builds from the registry of this repository, read the way the settings do.
        var root = FindRoot();
        using var target = new TemporaryDirectory();
        var registry = Path.Combine(root, "registry");
        PluginRegistry.Publish(registry, PluginRegistry.Read(registry).Entries, target.Path);

        var plugins = PluginList.Parse(File.ReadAllText(target.File(PluginRegistry.ListFile)));

        var sample = Assert.Single(plugins, plugin => plugin.Id == "Meerkat.Plugins.Sample");
        Assert.Equal("Disk", sample.Name);
        Assert.Equal(["windows", "linux"], sample.Platforms);
        Assert.Equal(typeof(IOverlayWidget).Assembly.GetName().Version!.Major, sample.Contracts);
        Assert.Equal(PluginRegistry.Read(registry).Entries.Count, plugins.Count);
    }

    [Theory]
    [InlineData("<Id>Acme.Deploys</Id>", "")]
    [InlineData("<Name>Deploys</Name>", "<Name>  </Name>")]
    [InlineData("https://example.org/acme/deploys", "http://example.org/acme/deploys")]
    [InlineData("https://example.org/acme/deploys", "file:///C:/Windows/System32/calc.exe")]
    [InlineData("https://example.org/acme/deploys", "not an address")]
    [InlineData("<Contracts>2</Contracts>", "<Contracts>two</Contracts>")]
    [InlineData("<Contracts>2</Contracts>", "<Contracts>-2</Contracts>")]
    [InlineData("<Platform>windows</Platform><Platform>linux</Platform>", "")]
    public void Entry_ThatLacksSomethingOrLinksElsewhere_IsLeftOut(string good, string bad)
    {
        var entry = Entry("Acme.Deploys");
        Assert.Contains(good, entry, StringComparison.Ordinal);

        var plugins = PluginList.Parse(List(entry.Replace(good, bad, StringComparison.Ordinal), Entry("Zeta")));

        Assert.Equal("Zeta", Assert.Single(plugins).Id);
    }

    [Fact]
    public void Entry_IsShownOnOneLine_AndOnce()
    {
        var plugins = PluginList.Parse(List(
            Entry("Acme.Deploys").Replace("<Name>Deploys</Name>", "<Name>\n  Deploys\n  and more </Name>", StringComparison.Ordinal),
            Entry("acme.deploys")));

        Assert.Equal("Deploys and more", Assert.Single(plugins).Name);
    }

    [Fact]
    public void WhatALaterListAdds_IsIgnored()
    {
        var plugins = PluginList.Parse(List(Entry("Acme.Deploys").Replace("</Plugin>", "<Download>https://example.org/acme.zip</Download></Plugin>", StringComparison.Ordinal)));

        Assert.Equal("Acme.Deploys", Assert.Single(plugins).Id);
    }

    [Theory]
    [InlineData("<html><body>Not found</body></html>")]
    [InlineData("<Plugins />")]
    [InlineData("{ \"plugins\": [] }")]
    [InlineData("")]
    [InlineData("<!DOCTYPE Plugins [<!ENTITY more SYSTEM \"file:///etc/passwd\">]><Plugins xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\">&more;</Plugins>")]
    public void WhatIsNoList_IsRefused(string text)
    {
        Assert.Throws<FormatException>(() => PluginList.Parse(text));
    }

    [Fact]
    public async Task Source_AsksTheWebsiteForTheList_AndNothingElse()
    {
        var handler = new Answers(HttpStatusCode.OK, List(Entry("Acme.Deploys")));
        using var source = new WebPluginListSource(handler);

        var text = await source.ReadAsync(CancellationToken.None);

        Assert.Equal("Acme.Deploys", Assert.Single(PluginList.Parse(text)).Id);
        Assert.Equal(["GET https://dominique-boerner.github.io/meerkat/registry/PluginList.xml"], handler.Requests);
    }

    [Fact]
    public async Task Source_SaysSoWhenTheWebsiteDoesNotHaveTheList()
    {
        using var source = new WebPluginListSource(new Answers(HttpStatusCode.NotFound, "Not found"));

        await Assert.ThrowsAsync<HttpRequestException>(() => source.ReadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Settings_AskForTheList_OnlyWhenTold()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys"), Entry("Zeta")) };
        var registry = Create(source);

        Assert.Equal(0, source.Asked);
        Assert.Empty(registry.Listed);
        Assert.Equal("Show what others built", registry.ButtonText);
        Assert.Contains("dominique-boerner.github.io", registry.Info, StringComparison.Ordinal);

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal(1, source.Asked);
        Assert.Equal(["Deploys", "Deploys"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal("by Acme", registry.Listed[0].Author);
        Assert.Null(registry.Message);
        Assert.False(registry.Failed);
        Assert.Equal("Read the list again", registry.ButtonText);
    }

    [Fact]
    public async Task Settings_SayWhatStandsAgainstAPlugin_AndWhichIsInstalled()
    {
        var source = new FakeSource
        {
            Text = List(
                Entry("Fits"),
                Entry("Installed.One"),
                Entry("Linux.Only", "<Platform>linux</Platform>"),
                Entry("Old.Contracts").Replace("<Contracts>2</Contracts>", "<Contracts>1</Contracts>", StringComparison.Ordinal),
                Entry("Installed.Elsewhere", "<Platform>linux</Platform>")),
        };
        var registry = Create(source, installed: ["installed.one", "Installed.Elsewhere"]);

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal(
            [null, "Installed.", "Runs on Linux only.", "Built for the contracts in version 1, this Meerkat brings 2.", "Installed. Runs on Linux only."],
            registry.Listed.Select(plugin => plugin.Note));
        Assert.Equal([true, true, false, false, false], registry.Listed.Select(plugin => plugin.Fits));
    }

    [Fact]
    public async Task Settings_OpenTheRepositoryOfAPlugin()
    {
        var opened = new List<Uri>();
        var registry = Create(new FakeSource { Text = List(Entry("Acme.Deploys")) }, open: opened.Add);
        await registry.LoadCommand.ExecuteAsync(null);

        registry.Listed[0].OpenCommand.Execute(null);

        Assert.Equal([new Uri("https://example.org/acme/deploys")], opened);
    }

    [Fact]
    public async Task Settings_KeepTheListTheyHad_WhenItCannotBeReadAgain()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        var registry = Create(source);
        await registry.LoadCommand.ExecuteAsync(null);

        source.Failure = new HttpRequestException("No such host is known.");
        await registry.LoadCommand.ExecuteAsync(null);

        Assert.True(registry.Failed);
        Assert.Equal("The list could not be read: No such host is known.", registry.Message);
        Assert.Single(registry.Listed);

        source.Failure = null;
        source.Text = "<html />";
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal("The list could not be read: What was read is not a list of plugins.", registry.Message);

        source.Failure = new TaskCanceledException();
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal("The list could not be read: the website did not answer in time.", registry.Message);
        Assert.Single(registry.Listed);
    }

    [Fact]
    public async Task Settings_SayThatNothingIsListed()
    {
        var registry = Create(new FakeSource { Text = List() });

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Nothing is listed yet.", registry.Message);
        Assert.False(registry.Failed);
        Assert.True(registry.IsLoaded);
    }

    internal static string List(params string[] entries) => $"<Plugins xmlns=\"{Namespace}\">{string.Concat(entries)}</Plugins>";

    [Fact]
    public async Task TheSearch_LeavesWhatHasEveryWordOfIt()
    {
        var source = new FakeSource { Text = List(
            Entry("Acme.Deploys"),
            "<Plugin><Id>Home.Printer</Id><Name>Printer</Name><Author>Somebody</Author><Description>Watches a printer.</Description>" +
            "<Repository>https://example.org/home/printer</Repository><Platforms><Platform>linux</Platform></Platforms><Contracts>2</Contracts></Plugin>") };
        var registry = Create(source);
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.All(registry.Listed, plugin => Assert.True(plugin.IsShown));
        Assert.Equal(["Windows · Linux", "Linux"], registry.Listed.Select(plugin => plugin.Platforms));

        // Name, author, description and Id are searched, whatever the case.
        registry.Query = "WATCHES somebody";
        Assert.Equal([false, true], registry.Listed.Select(plugin => plugin.IsShown));
        Assert.False(registry.NothingFound);

        registry.Query = "acme.deploys";
        Assert.Equal([true, false], registry.Listed.Select(plugin => plugin.IsShown));

        registry.Query = "printer deploys";
        Assert.True(registry.NothingFound);

        // What is searched for stays when the list is read again.
        registry.Query = "printer";
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal([false, true], registry.Listed.Select(plugin => plugin.IsShown));

        registry.Query = string.Empty;
        Assert.All(registry.Listed, plugin => Assert.True(plugin.IsShown));
        Assert.False(registry.NothingFound);
    }

    internal static string Entry(string id, string platforms = "<Platform>windows</Platform><Platform>linux</Platform>") =>
        $"<Plugin><Id>{id}</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says which version runs where.</Description>" +
        $"<Repository>https://example.org/acme/deploys</Repository><Platforms>{platforms}</Platforms><Contracts>2</Contracts></Plugin>";

    private static PluginRegistryViewModel Create(IPluginListSource source, IEnumerable<string>? installed = null, Action<Uri>? open = null) =>
        new(source, installed ?? [], "windows", 2, open ?? (_ => { }));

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

    internal sealed class FakeSource : IPluginListSource
    {
        public string Text { get; set; } = string.Empty;

        public Exception? Failure { get; set; }

        public int Asked { get; private set; }

        public Task<string> ReadAsync(CancellationToken cancellationToken)
        {
            Asked++;
            return Failure is null ? Task.FromResult(Text) : Task.FromException<string>(Failure);
        }
    }

    private sealed class Answers(HttpStatusCode status, string text) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri}");
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(text) });
        }
    }
}

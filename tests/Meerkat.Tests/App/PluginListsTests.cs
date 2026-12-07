using System.IO;
using System.Net;
using System.Net.Http;
using Meerkat.App.Plugins;
using Meerkat.App.SettingsUi;
using static Meerkat.Tests.App.PluginListTests;

namespace Meerkat.Tests.App;

/// <summary>
/// A team reads a list of its own next to the one of Meerkat, for the plugins it builds for itself.
/// </summary>
public sealed class PluginListsTests
{
    private static readonly Uri Team = new("https://git.acme.example/plugins/PluginList.xml");

    private const string Rollouts =
        "<Plugin><Id>Acme.Rollouts</Id><Name>Rollouts</Name><Author>Platform team</Author><Description>Says what is rolled out.</Description>" +
        "<Repository>https://git.acme.example/rollouts</Repository><Platforms><Platform>windows</Platform></Platforms><Contracts>2</Contracts></Plugin>";

    [Theory]
    [InlineData("https://git.acme.example/plugins/PluginList.xml", true)]
    [InlineData("  https://git.acme.example/list.xml  ", true)]
    [InlineData("http://git.acme.example/list.xml", false)]
    [InlineData("git.acme.example/list.xml", false)]
    [InlineData("file:///C:/lists/PluginList.xml", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AnAddress_IsAWholeOneOverHttps(string? text, bool expected) =>
        Assert.Equal(expected, PluginList.TryAddress(text, out _));

    [Fact]
    public void TheChoice_NamesTheListOfMeerkatFirst_AndLeavesOutWhatIsNoAddress()
    {
        Assert.Equal([PluginList.Address], PluginListChoice.Default.Addresses());

        var choice = new PluginListChoice(true, [Team.AbsoluteUri, "not an address", PluginList.Url, Team.AbsoluteUri, "http://plain.example/list.xml"]);
        Assert.Equal([PluginList.Address, Team], choice.Addresses());

        Assert.Equal([Team], (choice with { UsePublic = false }).Addresses());
        Assert.Empty(new PluginListChoice(false, []).Addresses());
    }

    [Fact]
    public async Task Source_ReadsAListThatWasAdded_ButOnlyOverHttps()
    {
        var handler = new Answers();
        using var source = new WebPluginListSource(handler);

        await source.ReadAsync(Team, CancellationToken.None);
        await Assert.ThrowsAsync<HttpRequestException>(() => source.ReadAsync(new Uri("http://git.acme.example/list.xml"), CancellationToken.None));

        Assert.Equal(["GET https://git.acme.example/plugins/PluginList.xml"], handler.Requests);
    }

    [Fact]
    public async Task BothLists_AreRead_AndEveryCardSaysWhereItIsFrom()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        source.Further[Team] = List(Rollouts);
        var registry = Create(source, new PluginListChoice(true, [Team.AbsoluteUri]));
        Assert.Equal("Load the lists", registry.ButtonText);
        Assert.Equal("from 2 lists · not read yet", registry.Origin);
        Assert.Contains("Asks dominique-boerner.github.io and git.acme.example for their lists", registry.Info, StringComparison.Ordinal);
        Assert.Equal(["Meerkat plugin list", "git.acme.example/plugins/PluginList.xml"], registry.Lists.Select(list => list.Title));
        Assert.Equal(["not read yet", "not read yet"], registry.Lists.Select(list => list.State));

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal([PluginList.Address, Team], source.AskedFor);
        Assert.Equal(["Deploys", "Rollouts"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal(
            ["by Acme · from Meerkat plugin list", "by Platform team · from git.acme.example"],
            registry.Listed.Select(plugin => plugin.Byline));
        Assert.Equal("from 2 lists · updated just now", registry.Origin);
        Assert.Equal("Reload", registry.ButtonText);
        Assert.Null(registry.Message);
        Assert.Equal("Platform team", registry.Find("acme.rollouts")?.Author);
    }

    [Fact]
    public async Task WithOneList_TheCardsDoNotSayWhereTheyAreFrom()
    {
        var registry = Create(new FakeSource { Text = List(Entry("Acme.Deploys")) }, PluginListChoice.Default);

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal("by Acme", Assert.Single(registry.Listed).Byline);
    }

    [Fact]
    public async Task APluginTwoListsName_IsTheOneOfTheListOfMeerkat()
    {
        // The list of the team offers something else under an Id the registry of Meerkat has.
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        source.Further[Team] = List(Rollouts.Replace("Acme.Rollouts", "acme.deploys", StringComparison.Ordinal), Rollouts);
        var registry = Create(source, new PluginListChoice(true, [Team.AbsoluteUri]));

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal(["Deploys", "Rollouts"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal("Acme", registry.Find("Acme.Deploys")?.Author);
    }

    [Fact]
    public async Task AListThatDoesNotAnswer_LeavesTheOtherOne_AndIsNamed()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        var store = new FakeStore();
        var registry = Create(source, new PluginListChoice(true, [Team.AbsoluteUri]), store);

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.True(registry.Failed);
        Assert.Equal("The list of git.acme.example could not be read: Nobody answers there.", registry.Message);
        Assert.Equal(["Deploys"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal([false, true], registry.Lists.Select(list => list.Failed));
        Assert.Equal(["updated just now", "not read yet"], registry.Lists.Select(list => list.State));
        Assert.Empty(store.Further);

        // Once it answers, nothing of the failure is left.
        source.Further[Team] = List(Rollouts);
        await registry.LoadCommand.ExecuteAsync(null);

        Assert.False(registry.Failed);
        Assert.Null(registry.Message);
        Assert.Equal([false, false], registry.Lists.Select(list => list.Failed));
        Assert.Equal(["Deploys", "Rollouts"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal(List(Rollouts), store.Further[Team].Text);
    }

    [Fact]
    public void AList_IsAdded_WithoutAskingAnybody_AndStored()
    {
        var source = new FakeSource();
        var chosen = new List<PluginListChoice>();
        var registry = Create(source, PluginListChoice.Default, choose: chosen.Add);

        registry.NewList = "git.acme.example/list.xml";
        registry.AddListCommand.Execute(null);
        Assert.Equal("A list is added by its whole address, which starts with https://.", registry.ListError);
        Assert.Single(registry.Lists);
        Assert.Empty(chosen);

        // Typing on takes the complaint away.
        registry.NewList = $" {Team.AbsoluteUri} ";
        Assert.Null(registry.ListError);
        registry.AddListCommand.Execute(null);

        Assert.Null(registry.ListError);
        Assert.Equal(string.Empty, registry.NewList);
        Assert.Equal([PluginList.Address, Team], registry.Lists.Select(list => list.Address));
        var choice = Assert.Single(chosen);
        Assert.True(choice.UsePublic);
        Assert.Equal([Team.AbsoluteUri], choice.Further);
        Assert.Equal(0, source.Asked);
        Assert.Equal("from 2 lists · not read yet", registry.Origin);

        // Neither it nor the list of Meerkat is added a second time.
        foreach (var known in new[] { Team.AbsoluteUri, PluginList.Url })
        {
            registry.NewList = known;
            registry.AddListCommand.Execute(null);
            Assert.Equal("This list is there already.", registry.ListError);
        }

        Assert.Equal(2, registry.Lists.Count);
        Assert.Single(chosen);
    }

    [Fact]
    public async Task AListThatIsRemoved_TakesItsPluginsAlong_AndIsForgotten()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        source.Further[Team] = List(Rollouts);
        var store = new FakeStore();
        var chosen = new List<PluginListChoice>();
        var registry = Create(source, new PluginListChoice(true, [Team.AbsoluteUri]), store, chosen.Add);
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.False(registry.Lists[0].CanRemove);
        Assert.True(registry.Lists[1].CanRemove);

        registry.Lists[1].RemoveCommand.Execute(null);

        Assert.Equal(["Deploys"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal("by Acme", registry.Listed[0].Byline);
        Assert.Null(registry.Find("Acme.Rollouts"));
        Assert.Equal([Team], store.Forgotten);
        Assert.Empty(Assert.Single(chosen).Further);
        Assert.Equal("from the Meerkat plugin list · updated just now", registry.Origin);

        // The list of Meerkat is not removed, whoever asks.
        registry.Lists[0].RemoveCommand.Execute(null);
        Assert.Single(registry.Lists);
    }

    [Fact]
    public async Task TheListOfMeerkat_CanBeSwitchedOff_AndIsNotAskedThen()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        source.Further[Team] = List(Rollouts);
        var store = new FakeStore();
        var chosen = new List<PluginListChoice>();
        var registry = Create(source, new PluginListChoice(true, [Team.AbsoluteUri]), store, chosen.Add);
        await registry.LoadCommand.ExecuteAsync(null);

        registry.Lists[0].IsUsed = false;

        Assert.False(Assert.Single(chosen).UsePublic);
        Assert.Equal(["Rollouts"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal("from git.acme.example · updated just now", registry.Origin);
        Assert.Equal(["switched off", "updated just now"], registry.Lists.Select(list => list.State));
        Assert.DoesNotContain("dominique-boerner.github.io", registry.Info, StringComparison.Ordinal);

        source.AskedFor.Clear();
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal([Team], source.AskedFor);

        // Switched on again, what was read of it is back without asking.
        registry.Lists[0].IsUsed = true;
        Assert.Equal([Team], source.AskedFor);
        Assert.Equal(["Deploys", "Rollouts"], registry.Listed.Select(plugin => plugin.Name));
        Assert.True(chosen[^1].UsePublic);
    }

    [Fact]
    public async Task WithNoList_NobodyIsAsked_AndThePageSaysWhatToDo()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        var registry = Create(source, new PluginListChoice(false, []));
        Assert.Equal("no list is read", registry.Origin);
        Assert.False(registry.Lists[0].IsUsed);

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal(0, source.Asked);
        Assert.Equal("No list is read. Switch on the list of Meerkat or add one of your own.", registry.Message);
        Assert.False(registry.IsLoaded);
    }

    [Fact]
    public void WhatWasKeptOfEveryList_IsThereAgain_AndTheAgeIsThatOfTheOldest()
    {
        var now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        var store = new FakeStore { Text = List(Entry("Acme.Deploys")), ReadAt = now.AddMinutes(-10) };
        store.Further[Team] = (List(Rollouts), now.AddHours(-3));
        var source = new FakeSource();

        var registry = new PluginRegistryViewModel(
            source, [], "windows", 2, _ => { }, store, () => now, choice: new PluginListChoice(true, [Team.AbsoluteUri]));

        Assert.Equal(0, source.Asked);
        Assert.Equal(["Deploys", "Rollouts"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal("from 2 lists · updated 3 h ago", registry.Origin);
        Assert.Equal(["updated 10 min ago", "updated 3 h ago"], registry.Lists.Select(list => list.State));
    }

    [Fact]
    public void TheFile_KeepsEveryListInAFileOfItsOwn_AndForgetsOne()
    {
        using var folder = new TemporaryDirectory();
        var store = new FilePluginListStore(Path.Combine(folder.Path, "kept", "plugin-list.xml"));
        var other = new Uri("https://git.acme.example/other/PluginList.xml");

        store.Save(PluginList.Address, "<Plugins>public</Plugins>");
        store.Save(Team, "<Plugins>team</Plugins>");
        store.Save(other, "<Plugins>other</Plugins>");

        Assert.Equal("<Plugins>public</Plugins>", store.Load(PluginList.Address)?.Text);
        Assert.Equal("<Plugins>team</Plugins>", store.Load(Team)?.Text);
        Assert.Equal("<Plugins>other</Plugins>", store.Load(other)?.Text);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(folder.Path, "kept"), "plugin-list*.xml").Length);

        store.Forget(Team);
        store.Forget(Team);

        Assert.Null(store.Load(Team));
        Assert.Equal("<Plugins>other</Plugins>", store.Load(other)?.Text);
        Assert.Equal("<Plugins>public</Plugins>", store.Load(PluginList.Address)?.Text);
    }

    private static PluginRegistryViewModel Create(
        FakeSource source,
        PluginListChoice choice,
        FakeStore? store = null,
        Action<PluginListChoice>? choose = null) =>
        new(source, [], "windows", 2, _ => { }, store, choice: choice, choose: choose);

    private sealed class Answers : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<Plugins />") });
        }
    }
}

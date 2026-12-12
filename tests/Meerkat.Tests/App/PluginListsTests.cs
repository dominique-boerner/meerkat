using System.IO;
using System.Net;
using System.Net.Http;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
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
        Assert.Equal([Team], choice.Added());

        Assert.Equal([Team], (choice with { UsePublic = false }).Addresses());
        Assert.Empty(new PluginListChoice(false, []).Addresses());

        // A list that is switched off is still one that was added, but not one to read.
        var off = choice with { Off = [Team.AbsoluteUri, "not an address"] };
        Assert.Equal([PluginList.Address], off.Addresses());
        Assert.Equal([Team], off.Added());
    }

    [Fact]
    public void TheChoice_ReadsNoListByItself_UnlessThatIsSwitchedOn()
    {
        var choice = new PluginListChoice(true, [Team.AbsoluteUri]);
        Assert.Empty(choice.ReadByItself());
        Assert.Empty((choice with { KeptUpToDate = [Team.AbsoluteUri] }).ReadByItself());

        // The list of Meerkat takes part as it is; one that was added only where that was said for it.
        Assert.Equal([PluginList.Address], (choice with { KeepUpToDate = true }).ReadByItself());
        Assert.Equal([PluginList.Address, Team], (choice with { KeepUpToDate = true, KeptUpToDate = [Team.AbsoluteUri, "not an address"] }).ReadByItself());

        // A list that is switched off is not read, by itself or otherwise.
        var off = choice with { UsePublic = false, Off = [Team.AbsoluteUri], KeepUpToDate = true, KeptUpToDate = [Team.AbsoluteUri] };
        Assert.Empty(off.ReadByItself());
    }

    [Fact]
    public void InANewInstallation_NoListIsReadByItself_AndWhatWasSwitchedOnIsThereAfterTheNextStart()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "settings.json");
        var settings = new SettingsService(file);
        Assert.False(settings.Current.KeepPluginsUpToDate);
        Assert.Empty(PluginListChoice.Of(settings.Current).ReadByItself());

        settings.Current.KeepPluginsUpToDate = true;
        settings.Current.PluginLists = [Team.AbsoluteUri];
        settings.Current.PluginListsKeptUpToDate = [Team.AbsoluteUri];
        settings.Save();

        Assert.Equal([PluginList.Address, Team], PluginListChoice.Of(new SettingsService(file).Current).ReadByItself());
    }

    [Fact]
    public void KeepingPluginsUpToDate_IsOffUntilItIsSwitchedOn_AndAListThatWasAddedIsNamedForItSeparately()
    {
        PluginListChoice? stored = null;
        var registry = Create(new FakeSource(), new PluginListChoice(true, [Team.AbsoluteUri]), choose: choice => stored = choice);

        Assert.False(registry.KeepsUpToDate);
        Assert.Equal([false, false], registry.Lists.Select(list => list.CanKeepUpToDate));
        Assert.Contains("when you press the button, and not before", registry.Info, StringComparison.Ordinal);
        Assert.DoesNotContain("once a day", registry.Info, StringComparison.Ordinal);

        registry.KeepsUpToDate = true;

        Assert.Equal([PluginList.Address], stored!.ReadByItself());
        Assert.Equal([false, true], registry.Lists.Select(list => list.CanKeepUpToDate));
        Assert.Contains("Asks dominique-boerner.github.io for its list of plugins when Meerkat starts and once a day", registry.Info, StringComparison.Ordinal);
        Assert.Contains("Asks git.acme.example when you press the button, and not before.", registry.Info, StringComparison.Ordinal);

        registry.Lists[1].KeepsUpToDate = true;

        Assert.Equal([PluginList.Address, Team], stored!.ReadByItself());
        Assert.Contains("Asks dominique-boerner.github.io and git.acme.example for their lists of plugins when Meerkat starts and once a day", registry.Info, StringComparison.Ordinal);

        registry.KeepsUpToDate = false;

        Assert.Empty(stored!.ReadByItself());
        Assert.Equal([false, false], registry.Lists.Select(list => list.CanKeepUpToDate));
    }

    [Fact]
    public void WhatWasChosenAboutKeepingPluginsUpToDate_IsThereWhenTheSettingsOpenAgain()
    {
        var stored = 0;
        var choice = new PluginListChoice(true, [Team.AbsoluteUri]) { KeepUpToDate = true, KeptUpToDate = [Team.AbsoluteUri] };

        var registry = Create(new FakeSource(), choice, choose: _ => stored++);

        Assert.True(registry.KeepsUpToDate);
        Assert.Equal([false, true], registry.Lists.Select(list => list.KeepsUpToDate));
        Assert.Equal([false, true], registry.Lists.Select(list => list.CanKeepUpToDate));
        Assert.Equal(0, stored);
    }

    [Fact]
    public void AListThatIsRemoved_IsNoLongerNamedForKeepingItsPluginsUpToDate()
    {
        PluginListChoice? stored = null;
        var choice = new PluginListChoice(true, [Team.AbsoluteUri]) { KeepUpToDate = true, KeptUpToDate = [Team.AbsoluteUri] };
        var registry = Create(new FakeSource(), choice, choose: chosen => stored = chosen);

        registry.Lists[1].RemoveCommand.Execute(null);

        Assert.Empty(stored!.KeptUpToDate);
        Assert.True(stored.KeepUpToDate);
    }

    [Fact]
    public async Task Source_ReadsAListThatWasAdded_ButOnlyOverHttps()
    {
        var handler = new Answers();
        using var source = new WebPluginListSource(handler);

        await source.ReadAsync(Team, null, CancellationToken.None);
        await Assert.ThrowsAsync<HttpRequestException>(() => source.ReadAsync(new Uri("http://git.acme.example/list.xml"), null, CancellationToken.None));

        Assert.Equal(["GET https://git.acme.example/plugins/PluginList.xml"], handler.Requests);
    }

    [Fact]
    public async Task BothLists_AreRead_AndEveryCardSaysWhereItIsFrom()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        source.Further[Team] = List(Rollouts);
        var registry = Create(source, new PluginListChoice(true, [Team.AbsoluteUri]));
        Assert.Equal("Load the lists", registry.ButtonText);
        Assert.Equal("from 2 lists", registry.From);
        Assert.Equal("not read yet", registry.Age);
        Assert.Contains("Asks dominique-boerner.github.io and git.acme.example for their lists", registry.Info, StringComparison.Ordinal);
        Assert.Equal(["Meerkat plugin list", "git.acme.example"], registry.Lists.Select(list => list.Name));
        Assert.Equal(
            ["dominique-boerner.github.io/meerkat/registry/PluginList.xml", "git.acme.example/plugins/PluginList.xml"],
            registry.Lists.Select(list => list.Detail));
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
        Assert.Equal(["just now", "just now"], registry.Lists.Select(list => list.State));
        Assert.Equal("git.acme.example/plugins/PluginList.xml · 1 plugin", registry.Lists[1].Detail);
    }

    [Fact]
    public async Task WithOneList_TheCardsDoNotSayWhereTheyAreFrom()
    {
        var registry = Create(new FakeSource { Text = List(Entry("Acme.Deploys")) }, PluginListChoice.Default);

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal("by Acme", Assert.Single(registry.Listed).Byline);
        Assert.Equal("from Meerkat plugin list", registry.From);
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
        Assert.Equal(["just now", "not read yet"], registry.Lists.Select(list => list.State));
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
    public async Task TheField_IsThereOnceItIsAskedFor_AndGoesWithTheLists()
    {
        var registry = Create(new FakeSource(), PluginListChoice.Default);
        Assert.False(registry.IsAdding);
        Assert.False(registry.ShowsTrustNote);

        registry.ShowsLists = true;
        registry.StartAddCommand.Execute(null);
        Assert.True(registry.IsAdding);
        Assert.True(registry.ShowsTrustNote);
        Assert.False(registry.CanAdd);
        Assert.False(registry.AddListCommand.CanExecute(null));

        registry.NewList = "git.acme";
        await registry.Checked;
        registry.CancelAddCommand.Execute(null);
        Assert.False(registry.IsAdding);
        Assert.Equal(string.Empty, registry.NewList);
        Assert.Null(registry.ListError);

        // Closing the lists closes the field, and nothing half typed is left in it.
        registry.StartAddCommand.Execute(null);
        registry.NewList = "https://git";
        registry.ShowsLists = false;
        Assert.False(registry.IsAdding);
        Assert.Equal(string.Empty, registry.NewList);
    }

    [Fact]
    public async Task AnAddress_IsAskedForItsList_BeforeItCanBeAdded()
    {
        var source = new FakeSource();
        source.Further[Team] = List(Rollouts, Entry("Acme.Deploys"));
        var store = new FakeStore();
        var chosen = new List<PluginListChoice>();
        var registry = Create(source, PluginListChoice.Default, store, chosen.Add);
        registry.StartAddCommand.Execute(null);

        registry.NewList = $" {Team.AbsoluteUri} ";
        await registry.Checked;

        Assert.Equal([Team], source.AskedFor);
        Assert.Equal("git.acme.example", registry.FoundName);
        Assert.Equal("2 plugins", registry.FoundDetail);
        Assert.Null(registry.ListError);
        Assert.False(registry.IsChecking);
        Assert.False(registry.ShowsTrustNote);
        Assert.True(registry.AddListCommand.CanExecute(null));

        // Nothing is added and nothing is stored before the user says so.
        Assert.Single(registry.Lists);
        Assert.Empty(chosen);
        Assert.Empty(store.Further);

        registry.AddListCommand.Execute(null);

        // It was read to find it, so its plugins are there without asking again.
        Assert.Equal([Team], source.AskedFor);
        Assert.Equal([PluginList.Address, Team], registry.Lists.Select(list => list.Address));
        Assert.True(registry.Lists[1].IsNew);
        Assert.True(registry.Lists[1].IsUsed);
        Assert.Equal("just now", registry.Lists[1].State);
        Assert.Equal("git.acme.example/plugins/PluginList.xml · 2 plugins", registry.Lists[1].Detail);
        Assert.Equal(["Rollouts", "Deploys"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal(List(Rollouts, Entry("Acme.Deploys")), store.Further[Team].Text);
        Assert.Equal([Team.AbsoluteUri], Assert.Single(chosen).Further);
        Assert.False(registry.IsAdding);
        Assert.Equal(string.Empty, registry.NewList);
        Assert.Null(registry.FoundName);
        Assert.Equal("from 2 lists", registry.From);
    }

    [Theory]
    [InlineData("git.acme.example/list.xml", "The address of a list starts with https://.")]
    [InlineData("http://git.acme.example/list.xml", "The address of a list starts with https://.")]
    [InlineData("https://dominique-boerner.github.io/meerkat/registry/PluginList.xml", "This list is there already.")]
    [InlineData("https://git.acme.example/plugins/PluginList.xml", "This list is there already.")]
    [InlineData("https://nobody.example/PluginList.xml", "No plugin list at this address · Nobody answers there.")]
    [InlineData("https://git.acme.example/missing", "No plugin list at this address · the server answered 404 Not Found")]
    [InlineData("https://git.acme.example/page", "No plugin list at this address · what is there is a page of the website, as one to sign in is. A list behind a sign-in is read from an address that takes an access token")]
    [InlineData("https://git.acme.example/other", "No plugin list at this address · what is there is not a list of plugins")]
    [InlineData("https://git.acme.example/slow", "No plugin list at this address · the server did not answer in time")]
    public async Task WhatIsNoList_IsNotAdded_AndThePageSaysWhy(string typed, string expected)
    {
        var source = new Sites();
        var chosen = new List<PluginListChoice>();
        var registry = new PluginRegistryViewModel(
            source, [], "windows", 2, _ => { }, choice: new PluginListChoice(true, [Team.AbsoluteUri]), choose: chosen.Add, wait: NoWait);
        registry.StartAddCommand.Execute(null);

        registry.NewList = typed;
        await registry.Checked;

        Assert.Equal(expected, registry.ListError);
        Assert.False(registry.CanAdd);
        Assert.False(registry.IsChecking);
        Assert.False(registry.AddListCommand.CanExecute(null));
        registry.AddListCommand.Execute(null);
        Assert.Equal(2, registry.Lists.Count);
        Assert.Empty(chosen);

        // Typing on takes the complaint away.
        registry.NewList = string.Empty;
        Assert.Null(registry.ListError);
        Assert.True(registry.ShowsTrustNote);
    }

    [Fact]
    public async Task WhileSomethingIsTyped_NobodyIsAsked_AndOnlyTheLastAddressCounts()
    {
        var source = new FakeSource();
        source.Further[Team] = List(Rollouts);
        var pauses = new List<TaskCompletionSource>();
        Task Wait(TimeSpan time, CancellationToken cancellationToken)
        {
            Assert.Equal(PluginRegistryViewModel.Pause, time);
            var pause = new TaskCompletionSource();
            cancellationToken.Register(() => pause.TrySetCanceled(cancellationToken));
            pauses.Add(pause);
            return pause.Task;
        }

        var registry = new PluginRegistryViewModel(source, [], "windows", 2, _ => { }, wait: Wait);
        registry.StartAddCommand.Execute(null);

        registry.NewList = "https://git.acme.example/plugins/";
        var first = registry.Checked;
        registry.NewList = Team.AbsoluteUri;
        await first;

        // The first address was typed over before the pause was over.
        Assert.Equal(0, source.Asked);
        Assert.Null(registry.ListError);

        pauses[^1].SetResult();
        await registry.Checked;

        Assert.Equal([Team], source.AskedFor);
        Assert.True(registry.CanAdd);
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
        Assert.Equal("from Meerkat plugin list · updated just now", registry.Origin);

        // The list of Meerkat is not removed, whoever asks.
        registry.Lists[0].RemoveCommand.Execute(null);
        Assert.Single(registry.Lists);
    }

    [Fact]
    public async Task AList_CanBeSwitchedOff_AndIsNotAskedThen()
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
        Assert.Equal(["switched off", "just now"], registry.Lists.Select(list => list.State));
        Assert.DoesNotContain("dominique-boerner.github.io", registry.Info, StringComparison.Ordinal);

        source.AskedFor.Clear();
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal([Team], source.AskedFor);

        // Switched on again, what was read of it is back without asking.
        registry.Lists[0].IsUsed = true;
        Assert.Equal([Team], source.AskedFor);
        Assert.Equal(["Deploys", "Rollouts"], registry.Listed.Select(plugin => plugin.Name));
        Assert.True(chosen[^1].UsePublic);

        // A list that was added is switched off the same way, and stays one that was added.
        registry.Lists[1].IsUsed = false;
        Assert.Equal([Team.AbsoluteUri], chosen[^1].Further);
        Assert.Equal([Team.AbsoluteUri], chosen[^1].Off);
        Assert.Equal(["Deploys"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal("from Meerkat plugin list", registry.From);
        Assert.Empty(store.Forgotten);

        source.AskedFor.Clear();
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal([PluginList.Address], source.AskedFor);
    }

    [Fact]
    public void AListThatWasSwitchedOff_IsThereTheNextTime_SwitchedOff()
    {
        var store = new FakeStore { Text = List(Entry("Acme.Deploys")), ReadAt = DateTimeOffset.UtcNow };
        store.Further[Team] = (List(Rollouts), DateTimeOffset.UtcNow);

        var registry = Create(new FakeSource(), new PluginListChoice(true, [Team.AbsoluteUri], [Team.AbsoluteUri]), store);

        Assert.Equal([true, false], registry.Lists.Select(list => list.IsUsed));
        Assert.Equal(["Deploys"], registry.Listed.Select(plugin => plugin.Name));
        Assert.Equal("switched off", registry.Lists[1].State);
    }

    [Fact]
    public async Task WithNoList_NobodyIsAsked_AndThePageSaysWhatToDo()
    {
        var source = new FakeSource { Text = List(Entry("Acme.Deploys")) };
        var registry = Create(source, new PluginListChoice(false, []));
        Assert.Equal("from no list", registry.Origin);
        Assert.Null(registry.Age);
        Assert.False(registry.Lists[0].IsUsed);

        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal(0, source.Asked);
        Assert.Equal("No list is read. Switch one on or add one of your own.", registry.Message);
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
        Assert.Equal(["10 min ago", "3 h ago"], registry.Lists.Select(list => list.State));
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

    private static Task NoWait(TimeSpan time, CancellationToken cancellationToken) => Task.CompletedTask;

    private static PluginRegistryViewModel Create(
        FakeSource source,
        PluginListChoice choice,
        FakeStore? store = null,
        Action<PluginListChoice>? choose = null) =>
        new(source, [], "windows", 2, _ => { }, store, choice: choice, choose: choose, wait: NoWait);

    /// <summary>Addresses that answer with everything but a list.</summary>
    private sealed class Sites : IPluginListSource
    {
        public Task<string> ReadAsync(Uri address, string? token, CancellationToken cancellationToken) => address.AbsolutePath switch
        {
            "/missing" => Task.FromException<string>(new HttpRequestException("Response status code does not indicate success: 404 (Not Found).", null, HttpStatusCode.NotFound)),
            "/page" => Task.FromResult("<html />"),
            "/other" => Task.FromResult("<Feed />"),
            "/slow" => Task.FromException<string>(new TaskCanceledException()),
            _ => Task.FromException<string>(new HttpRequestException("Nobody answers there.")),
        };
    }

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

using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Meerkat.App.Plugins;
using Meerkat.App.SettingsUi;
using Meerkat.Tests.Git;
using static Meerkat.Tests.App.PluginListTests;

namespace Meerkat.Tests.App;

/// <summary>
/// A team keeps its list on a server that wants a sign-in. Meerkat signs in with an access token,
/// which goes to the host of that list and to nobody else.
/// </summary>
public sealed class PluginListSignInTests : IDisposable
{
    private const string Token = "glpat-what-the-team-may-read";

    private static readonly Uri Team = new("https://git.acme.example/api/v4/projects/7/repository/files/PluginList.xml/raw?ref=main");

    private readonly TemporaryDirectory _root = new();

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData("https://git.acme.example/api/v4/projects/7/packages/generic/rollouts/1.4.0/Acme.Rollouts.zip", true)]
    [InlineData("https://GIT.ACME.EXAMPLE/other.zip", true)]
    [InlineData("https://git.acme.example:443/other.zip", true)]
    [InlineData("https://git.acme.example:8443/other.zip", false)]
    [InlineData("https://cdn.acme.example/Acme.Rollouts.zip", false)]
    [InlineData("https://acme.example/Acme.Rollouts.zip", false)]
    [InlineData("https://git.acme.example.evil.example/Acme.Rollouts.zip", false)]
    [InlineData("http://git.acme.example/Acme.Rollouts.zip", false)]
    public void TheToken_GoesToTheHostOfItsList_AndToNoOther(string target, bool sent)
    {
        var tokens = new PluginListTokens(new InMemorySecretStore());
        Assert.True(tokens.Keep(Team, Token));

        Assert.Equal(sent ? Token : null, tokens.For(Team, new Uri(target)));
    }

    [Fact]
    public void TheToken_IsKeptByTheSecretStore_UnderANameThatDoesNotSayWhereTheListIs()
    {
        var secrets = new InMemorySecretStore();
        var tokens = new PluginListTokens(secrets);
        Assert.Null(tokens.Of(Team));

        Assert.True(tokens.Keep(Team, Token));

        var kept = Assert.Single(secrets.Secrets);
        Assert.StartsWith("plugin-list/", kept.Key, StringComparison.Ordinal);
        Assert.DoesNotContain("acme", kept.Key, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Token, kept.Value);
        Assert.Equal(Token, tokens.Of(Team));
        Assert.Null(tokens.Of(new Uri("https://git.acme.example/another/PluginList.xml")));

        Assert.True(tokens.Forget(Team));
        Assert.Empty(secrets.Secrets);
        Assert.Null(tokens.Of(Team));
    }

    [Fact]
    public void TheListOfMeerkat_NeverHasAToken_WhateverTheSecretStoreHolds()
    {
        var secrets = new InMemorySecretStore();
        var tokens = new PluginListTokens(secrets);

        Assert.False(tokens.Keep(PluginList.Address, Token));
        Assert.Empty(secrets.Secrets);

        // Not even where the store holds one under its name, which somebody else wrote there.
        tokens.Keep(Team, Token);
        var whatever = new PluginListTokens(new Renaming(secrets));
        Assert.Equal(Token, whatever.Of(Team));
        Assert.Null(whatever.Of(PluginList.Address));
        Assert.Null(whatever.For(PluginList.Address, PluginList.Address));
    }

    [Theory]
    [InlineData("glpat-Abc_123.def", true)]
    [InlineData("", false)]
    [InlineData("two words", false)]
    [InlineData("line\nbreak", false)]
    [InlineData("tab\there", false)]
    [InlineData("schlüssel", false)]
    public void AToken_IsSomethingVisibleWithoutABlank(string text, bool expected)
    {
        Assert.Equal(expected, PluginListTokens.IsToken(text));
        Assert.Equal(expected, new PluginListTokens(new InMemorySecretStore()).Keep(Team, text));
    }

    [Fact]
    public void AStoreThatFails_IsToldAsNotKept_AndNotAsACrash()
    {
        var tokens = new PluginListTokens(new Broken());

        Assert.False(tokens.Keep(Team, Token));
        Assert.False(tokens.Forget(Team));
        Assert.Null(tokens.Of(Team));
    }

    [Fact]
    public async Task TheSources_SignInWithTheToken_AndSendNothingWithoutOne()
    {
        var handler = new Answers();
        using var lists = new WebPluginListSource(handler);
        using var downloads = new WebPluginDownloadSource(handler);

        await lists.ReadAsync(Team, Token, CancellationToken.None);
        await lists.ReadAsync(Team, null, CancellationToken.None);
        await downloads.ReadAsync(new Uri("https://git.acme.example/Acme.Rollouts.zip"), Token, CancellationToken.None);
        await downloads.ReadAsync(new Uri("https://git.acme.example/Acme.Rollouts.zip"), null, CancellationToken.None);

        Assert.Equal([$"Bearer {Token}", null, $"Bearer {Token}", null], handler.Authorizations);

        // What cannot be a header is not sent, and not in part either.
        await Assert.ThrowsAsync<HttpRequestException>(() => lists.ReadAsync(Team, "line\nbreak", CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => downloads.ReadAsync(Team, "two words", CancellationToken.None));
        Assert.Equal(4, handler.Authorizations.Count);
    }

    [Fact]
    public async Task AListBehindASignIn_AsksForAToken_AndIsAddedWithIt()
    {
        var server = new Server();
        var secrets = new InMemorySecretStore();
        var store = new FakeStore();
        var registry = Create(server, secrets, store: store);
        registry.StartAddCommand.Execute(null);
        Assert.False(registry.AsksForToken);

        // The server tells a stranger that there is nothing, as GitLab does for what is not public.
        registry.NewList = Team.AbsoluteUri;
        await registry.Checked;

        Assert.True(registry.AsksForToken);
        Assert.False(registry.CanAdd);
        Assert.Equal(
            "No plugin list at this address · the server answered 404 Not Found. If the list needs a sign-in, enter an access token for git.acme.example.",
            registry.ListError);

        registry.NewToken = "glpat-of-somebody-else";
        await registry.Checked;

        Assert.Equal("git.acme.example did not take the access token · the server answered 401 Unauthorized", registry.ListError);
        Assert.False(registry.CanAdd);
        Assert.True(registry.AsksForToken);

        registry.NewToken = "two words";
        await registry.Checked;
        Assert.Equal("This is no access token: it has a blank or another character in it that no token has.", registry.ListError);
        Assert.Equal(2, server.Asked.Count);

        registry.NewToken = $" {Token} ";
        await registry.Checked;

        Assert.Null(registry.ListError);
        Assert.Equal("git.acme.example", registry.FoundName);
        Assert.Equal("1 plugin", registry.FoundDetail);
        Assert.Equal((Team, Token), server.Asked[^1]);

        // Nothing is kept before the user says so, the token least of all.
        Assert.Empty(secrets.Secrets);
        Assert.Empty(store.Further);
        Assert.DoesNotContain("access token", registry.Info, StringComparison.Ordinal);

        registry.AddListCommand.Execute(null);

        Assert.Equal(Token, Assert.Single(secrets.Secrets).Value);
        Assert.True(registry.Lists[1].HasToken);
        Assert.Equal("Change token", registry.Lists[1].TokenText);
        Assert.Equal(["Rollouts"], registry.Listed.Select(plugin => plugin.Name).Where(name => name == "Rollouts"));
        Assert.False(registry.AsksForToken);
        Assert.Equal(string.Empty, registry.NewToken);
        Assert.Contains("sent to the host of that list only", registry.Info, StringComparison.Ordinal);

        // Read again, each list is asked the way it is read: the one of Meerkat without anything.
        server.Asked.Clear();
        await registry.LoadCommand.ExecuteAsync(null);

        Assert.Equal([(PluginList.Address, null), (Team, Token)], server.Asked);
        Assert.Null(registry.Message);
    }

    [Fact]
    public async Task AnotherAddress_GetsNothingOfATokenThatWasTypedForTheFirst()
    {
        var server = new Server();
        var registry = Create(server, new InMemorySecretStore());
        registry.StartAddCommand.Execute(null);
        registry.NewList = Team.AbsoluteUri;
        await registry.Checked;
        registry.NewToken = Token;
        await registry.Checked;
        Assert.True(registry.CanAdd);

        registry.NewList = "https://elsewhere.example/PluginList.xml";
        await registry.Checked;

        Assert.Equal(string.Empty, registry.NewToken);
        Assert.False(registry.CanAdd);
        Assert.Equal((new Uri("https://elsewhere.example/PluginList.xml"), null), server.Asked[^1]);
        Assert.DoesNotContain(server.Asked, asked => asked.Address.Host != Team.Host && asked.Token is not null);
    }

    [Fact]
    public async Task APageToSignIn_IsNoList_AndThePageSaysWhatToUseInstead()
    {
        var server = new Server();
        server.Pages.Add(new Uri("https://git.acme.example/plugins/-/raw/main/PluginList.xml"));
        var registry = Create(server, new InMemorySecretStore());
        registry.StartAddCommand.Execute(null);

        registry.NewList = "https://git.acme.example/plugins/-/raw/main/PluginList.xml";
        await registry.Checked;

        Assert.Equal(
            "No plugin list at this address · what is there is a page of the website, as one to sign in is. " +
            "A list behind a sign-in is read from an address that takes an access token",
            registry.ListError);

        // A token would not help there, so none is asked for.
        Assert.False(registry.AsksForToken);
    }

    [Fact]
    public async Task WhereNoListIsSignedInTo_NoTokenIsAskedFor()
    {
        var registry = new PluginRegistryViewModel(new Server(), [], "windows", 2, _ => { }, wait: NoWait);
        registry.StartAddCommand.Execute(null);

        registry.NewList = Team.AbsoluteUri;
        await registry.Checked;

        Assert.False(registry.AsksForToken);
        Assert.Equal("No plugin list at this address · the server answered 404 Not Found", registry.ListError);
    }

    [Fact]
    public async Task TheTokenOfAList_IsChangedAndTakenAway_WhereTheListStands()
    {
        var server = new Server();
        var secrets = new InMemorySecretStore();
        var registry = Create(server, secrets, new PluginListChoice(true, [Team.AbsoluteUri]));
        var list = registry.Lists[1];
        Assert.False(registry.Lists[0].CanSignIn);
        Assert.True(list.CanSignIn);
        Assert.False(list.HasToken);
        Assert.Equal("Add token", list.TokenText);

        // Without a token the server wants a sign-in, and the page says where to enter one.
        server.Refusal = HttpStatusCode.Unauthorized;
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal(
            "The list of git.acme.example could not be read: git.acme.example asks for a sign-in. Enter an access token at the list.",
            registry.Message);

        list.EditTokenCommand.Execute(null);
        Assert.True(list.IsEditingToken);
        list.NewToken = "two words";
        list.SaveTokenCommand.Execute(null);
        Assert.NotNull(list.TokenError);
        Assert.True(list.IsEditingToken);
        Assert.Empty(secrets.Secrets);

        list.NewToken = "glpat-that-ran-out";
        list.SaveTokenCommand.Execute(null);
        Assert.True(list.HasToken);
        Assert.False(list.IsEditingToken);
        Assert.Equal(string.Empty, list.NewToken);
        Assert.Null(list.TokenError);
        Assert.Contains("sent to the host of that list only", registry.Info, StringComparison.Ordinal);

        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Equal(
            "The list of git.acme.example could not be read: git.acme.example did not take the access token. Enter a new one at the list.",
            registry.Message);

        list.EditTokenCommand.Execute(null);
        list.NewToken = Token;
        list.SaveTokenCommand.Execute(null);
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.Null(registry.Message);
        Assert.Equal(Token, Assert.Single(secrets.Secrets).Value);

        // Saved empty, the list is read without a token again.
        list.EditTokenCommand.Execute(null);
        list.SaveTokenCommand.Execute(null);
        Assert.False(list.HasToken);
        Assert.Empty(secrets.Secrets);
        Assert.DoesNotContain("access token", registry.Info, StringComparison.Ordinal);

        // What was typed and not saved is gone.
        list.EditTokenCommand.Execute(null);
        list.NewToken = Token;
        list.CancelTokenCommand.Execute(null);
        Assert.Equal(string.Empty, list.NewToken);
        Assert.Empty(secrets.Secrets);
    }

    [Fact]
    public void TheLists_StayWhileAFieldIsThere_SoThatWhatGoesIntoItCanBeCopiedElsewhere()
    {
        var registry = Create(new Server(), new InMemorySecretStore(), new PluginListChoice(true, [Team.AbsoluteUri]));
        var changes = new List<string?>();
        registry.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        registry.ShowsLists = true;
        Assert.False(registry.KeepsListsOpen);

        registry.StartAddCommand.Execute(null);
        Assert.True(registry.KeepsListsOpen);
        Assert.Contains(nameof(PluginRegistryViewModel.KeepsListsOpen), changes);
        registry.CancelAddCommand.Execute(null);
        Assert.False(registry.KeepsListsOpen);

        changes.Clear();
        registry.Lists[1].EditTokenCommand.Execute(null);
        Assert.True(registry.KeepsListsOpen);
        Assert.Contains(nameof(PluginRegistryViewModel.KeepsListsOpen), changes);

        // Closed where they are opened, the lists take the field along, and what was typed into it.
        registry.Lists[1].NewToken = Token;
        registry.ShowsLists = false;
        Assert.False(registry.Lists[1].IsEditingToken);
        Assert.Equal(string.Empty, registry.Lists[1].NewToken);
        Assert.False(registry.KeepsListsOpen);

        // A list that goes while its field is there does not keep them open either.
        registry.Lists[1].EditTokenCommand.Execute(null);
        registry.Lists[1].RemoveCommand.Execute(null);
        Assert.False(registry.KeepsListsOpen);
    }

    [Fact]
    public void AListThatIsRemoved_TakesItsTokenAlong()
    {
        var secrets = new InMemorySecretStore();
        new PluginListTokens(secrets).Keep(Team, Token);
        var registry = Create(new Server(), secrets, new PluginListChoice(true, [Team.AbsoluteUri]));
        Assert.True(registry.Lists[1].HasToken);

        registry.Lists[1].RemoveCommand.Execute(null);

        Assert.Empty(secrets.Secrets);
    }

    [Fact]
    public async Task APlugin_IsFetchedWithTheTokenOfItsList_OnlyWhereItLiesOnTheHostOfTheList()
    {
        var zip = Zip("Acme.Rollouts.dll");
        var downloads = new Downloads(zip);
        var tokens = new PluginListTokens(new InMemorySecretStore());
        tokens.Keep(Team, Token);
        var installer = new PluginInstaller(downloads, Path.Combine(_root.Path, "plugins-waiting"), tokens);
        var own = new Uri("https://git.acme.example/api/v4/projects/7/packages/generic/rollouts/1.4.0/Acme.Rollouts.zip");
        var elsewhere = new Uri("https://downloads.example/Acme.Rollouts.zip");

        await installer.StageAsync(Entry(own, zip), Team, CancellationToken.None);
        await installer.StageAsync(Entry(elsewhere, zip), Team, CancellationToken.None);
        await installer.StageAsync(Entry(own, zip), PluginList.Address, CancellationToken.None);
        await installer.StageAsync(Entry(own, zip), CancellationToken.None);

        Assert.Equal([(own, Token), (elsewhere, null), (own, null), (own, null)], downloads.Asked);

        // The card of a plugin fetches it as a plugin of its list.
        downloads.Asked.Clear();
        var card = new ListedPluginViewModel(Entry(own, zip), isInstalled: false, "windows", 2, _ => { }, installer: installer, list: Team);
        card.InstallCommand.Execute(null);
        await card.ConfirmInstallCommand.ExecuteAsync(null);

        Assert.True(card.IsStaged);
        Assert.Equal([(own, Token)], downloads.Asked);
    }

    [Fact]
    public async Task AServerThatWantsASignIn_IsNamedWithWhatHelps()
    {
        var zip = Zip("Acme.Rollouts.dll");
        var tokens = new PluginListTokens(new InMemorySecretStore());
        var installer = new PluginInstaller(new Downloads(null), Path.Combine(_root.Path, "plugins-waiting"), tokens);
        var own = new Uri("https://git.acme.example/Acme.Rollouts.zip");
        var elsewhere = new Uri("https://downloads.example/Acme.Rollouts.zip");
        async Task<string> Why(Uri url) =>
            (await Assert.ThrowsAsync<PluginInstallException>(() => installer.StageAsync(Entry(url, zip), Team, CancellationToken.None))).Message;

        Assert.Equal("git.acme.example asks for a sign-in. Enter an access token at the list the plugin is from.", await Why(own));
        Assert.Equal(
            "downloads.example asks for a sign-in, and the access token of a list is only sent to the host of that list.",
            await Why(elsewhere));

        tokens.Keep(Team, Token);
        Assert.Equal("git.acme.example did not take the access token of the list. Nothing was installed.", await Why(own));
        Assert.Equal(
            "downloads.example asks for a sign-in, and the access token of a list is only sent to the host of that list.",
            await Why(elsewhere));
    }

    private static Task NoWait(TimeSpan time, CancellationToken cancellationToken) => Task.CompletedTask;

    private static PluginRegistryViewModel Create(
        Server server,
        InMemorySecretStore secrets,
        PluginListChoice? choice = null,
        FakeStore? store = null) =>
        new(server, [], "windows", 2, _ => { }, store, choice: choice, wait: NoWait, tokens: new PluginListTokens(secrets));

    private static PluginDescription Entry(Uri download, byte[] zip) =>
        new("Acme.Rollouts", "Rollouts", "Platform team", "Says what is rolled out.", new Uri("https://git.acme.example/rollouts"), ["windows", "linux"], 2)
        {
            Version = "1.4.0",
            Download = new PluginDownload(download, Convert.ToHexStringLower(SHA256.HashData(zip))),
        };

    private static byte[] Zip(string name)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write("assembly");
        }

        return stream.ToArray();
    }

    /// <summary>
    /// A server whose list is read with a token: a stranger is told there is nothing, and a token it
    /// does not know is turned away.
    /// </summary>
    private sealed class Server : IPluginListSource
    {
        private const string Rollouts =
            "<Plugin><Id>Acme.Rollouts</Id><Name>Rollouts</Name><Author>Platform team</Author><Description>Says what is rolled out.</Description>" +
            "<Repository>https://git.acme.example/rollouts</Repository><Platforms><Platform>windows</Platform></Platforms><Contracts>2</Contracts></Plugin>";

        public List<(Uri Address, string? Token)> Asked { get; } = [];

        /// <summary>Addresses that answer with a page of the website, whoever asks.</summary>
        public List<Uri> Pages { get; } = [];

        /// <summary>What a stranger is answered with.</summary>
        public HttpStatusCode Refusal { get; set; } = HttpStatusCode.NotFound;

        public Task<string> ReadAsync(Uri address, string? token, CancellationToken cancellationToken)
        {
            Asked.Add((address, token));
            if (address == PluginList.Address)
            {
                return Task.FromResult(List(PluginListTests.Entry("Acme.Deploys")));
            }

            if (Pages.Contains(address))
            {
                return Task.FromResult("<!DOCTYPE html>\n<html><head><title>Sign in</title></head><body /></html>");
            }

            var status = address != Team || token is null ? Refusal : token == Token ? HttpStatusCode.OK : HttpStatusCode.Unauthorized;
            return status == HttpStatusCode.OK
                ? Task.FromResult(List(Rollouts))
                : Task.FromException<string>(new HttpRequestException($"Response status code does not indicate success: {(int)status}.", null, status));
        }
    }

    /// <param name="content">What is fetched; null for a server that wants a sign-in and gets none it takes.</param>
    private sealed class Downloads(byte[]? content) : IPluginDownloadSource
    {
        public List<(Uri Url, string? Token)> Asked { get; } = [];

        public Task<byte[]> ReadAsync(Uri url, string? token, CancellationToken cancellationToken)
        {
            Asked.Add((url, token));
            return content is null
                ? Task.FromException<byte[]>(new HttpRequestException("Response status code does not indicate success: 401 (Unauthorized).", null, HttpStatusCode.Unauthorized))
                : Task.FromResult(content);
        }
    }

    private sealed class Answers : HttpMessageHandler
    {
        public List<string?> Authorizations { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorizations.Add(request.Headers.Authorization?.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<Plugins />") });
        }
    }

    /// <summary>A store that answers with the one secret it holds, whatever it is asked for.</summary>
    private sealed class Renaming(InMemorySecretStore inner) : Meerkat.Abstractions.IWidgetSecretStore
    {
        public string? Read(string key) => inner.Secrets.Values.FirstOrDefault();

        public void Write(string key, string secret) => inner.Write(key, secret);

        public void Delete(string key) => inner.Delete(key);
    }

    private sealed class Broken : Meerkat.Abstractions.IWidgetSecretStore
    {
        public string? Read(string key) => null;

        public void Write(string key, string secret) => throw new InvalidOperationException("The keyring did not answer.");

        public void Delete(string key) => throw new InvalidOperationException("The keyring did not answer.");
    }
}

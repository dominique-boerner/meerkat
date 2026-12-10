using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Tests.Git;

/// <summary>Servers behind Cloudflare Access: what is sent where, and what happens to the service token.</summary>
public sealed class GitCloudflareAccessTests
{
    private const string Token = "glpat-token";
    private const string ClientId = "0123.access";
    private const string Secret = "cf-secret-4711";

    private static readonly CloudflareAccessCredentials Credentials = new(ClientId, Secret);

    private readonly RecordingGitServer _server = new();
    private readonly MemorySettingsStore _store = new();
    private readonly InMemorySecretStore _secrets = new();

    private static GitWidgetSettings Settings(string url = "https://git.example.com") =>
        new() { ServerUrl = url, CloudflareAccessClientId = ClientId };

    private IGitProvider CreateProvider(GitWidgetSettings settings, CloudflareAccessCredentials? access) =>
        new GitProviderFactory(() => _server).Create(settings, Token, access)!;

    [Fact]
    public async Task TheServiceToken_GoesToTheConfiguredServer()
    {
        using var provider = CreateProvider(Settings("https://git.example.com:8443"), new($" {ClientId} ", $"{Secret}\n"));

        await provider.GetUserNameAsync(CancellationToken.None);

        var request = Assert.Single(_server.Requests);
        Assert.Equal("https://git.example.com:8443/api/v4/user", request.Url);
        Assert.Equal(Token, request.Headers["PRIVATE-TOKEN"]);
        Assert.Equal(ClientId, request.Headers["CF-Access-Client-Id"]);
        Assert.Equal(Secret, request.Headers["CF-Access-Client-Secret"]);
    }

    [Fact]
    public async Task WithoutCredentials_NoHeaderOfCloudflareIsSent()
    {
        using var provider = CreateProvider(Settings(), access: null);

        await provider.GetUserNameAsync(CancellationToken.None);

        Assert.DoesNotContain(Assert.Single(_server.Requests).Headers.Keys, name => name.StartsWith("CF-", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("https://github.com", false)]
    [InlineData("https://github.example.com", true)]
    public async Task GitHub_GetsTheServiceTokenOnlyWhereItsApiIsOnTheConfiguredServer(string url, bool isSent)
    {
        var settings = Settings(url);
        settings.Provider = GitProviderKind.GitHub;
        using var provider = CreateProvider(settings, Credentials);

        await provider.GetUserNameAsync(CancellationToken.None);

        Assert.Equal(isSent, Assert.Single(_server.Requests).Headers.ContainsKey("CF-Access-Client-Secret"));
    }

    [Fact]
    public void OverPlainHttp_NothingIsSent()
    {
        Assert.Throws<GitProviderException>(() => CreateProvider(Settings("http://git.example.com"), Credentials));
        Assert.Empty(_server.Requests);
    }

    [Theory]
    [InlineData("a\r\nX-Other: b")]
    [InlineData("sécret")]
    [InlineData("two words")]
    public void ASecretThatCannotBeSent_IsRefusedWithoutQuotingIt(string secret)
    {
        var exception = Assert.Throws<GitProviderException>(() => CreateProvider(Settings(), new(ClientId, secret)));

        Assert.DoesNotContain(secret, exception.ToString());
    }

    [Theory]
    [InlineData("https://acme.cloudflareaccess.com/cdn-cgi/access/login/git.example.com?meta=eyJ")]
    [InlineData("/cdn-cgi/access/login/git.example.com")]
    public async Task ARedirectToTheLoginOfAccess_IsReportedAndNotFollowed(string location)
    {
        _server.Answer = _ => RecordingGitServer.Redirect(HttpStatusCode.Found, location);
        using var provider = CreateProvider(Settings(), Credentials);

        var exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetUserNameAsync(CancellationToken.None));

        Assert.Equal("Blocked by Cloudflare Access: check the service token.", exception.Message);
        Assert.Equal(GitFailureKind.Other, exception.Kind);
        Assert.Single(_server.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task ABlockPageOfCloudflare_IsToldFromARefusalOfTheServer(HttpStatusCode status)
    {
        _server.Answer = _ =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent("<html></html>", Encoding.UTF8, "text/html") };
            response.Headers.TryAddWithoutValidation("Server", "cloudflare");
            return response;
        };
        using var provider = CreateProvider(Settings(), Credentials);

        var exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetUserNameAsync(CancellationToken.None));

        Assert.Equal("Blocked by Cloudflare Access: check the service token.", exception.Message);

        // The same status from the server itself, which answers in JSON, keeps its own meaning.
        _server.Answer = _ => new HttpResponseMessage(status) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetUserNameAsync(CancellationToken.None));
        Assert.DoesNotContain("Cloudflare", exception.Message);
    }

    // With the handler of the application and real connections: it must not follow redirects by itself.
    [Fact]
    public async Task OverTheNetwork_NothingReachesTheServerARedirectNames()
    {
        using var certificate = LoopbackServer.CreateCertificate();
        using var elsewhere = new TcpListener(IPAddress.Loopback, 0);
        using var configured = new TcpListener(IPAddress.Loopback, 0);
        elsewhere.Start();
        configured.Start();
        var port = ((IPEndPoint)configured.LocalEndpoint).Port;
        var otherPort = ((IPEndPoint)elsewhere.LocalEndpoint).Port;
        var request = LoopbackServer.RedirectOnce(configured, certificate, $"https://127.0.0.1:{otherPort}/api/v4/user");

        using var provider = LoopbackServer.CreateFactory(certificate)
            .Create(Settings($"https://127.0.0.1:{port}"), Token, Credentials)!;

        var exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetUserNameAsync(CancellationToken.None));

        Assert.Contains($"127.0.0.1:{otherPort}", exception.Message);
        Assert.Contains($"CF-Access-Client-Secret: {Secret}", await request);
        Assert.False(elsewhere.Pending());
    }

    [Fact]
    public void TheClientSecretIsBoundToHostAndPort_AndNeverPartOfTheSettings()
    {
        var source = new GitSettingsSource(_store, _secrets);
        var settings = Settings("https://Git.Example.com");

        source.Update(settings, $" {Secret}\n");

        Assert.Equal(Secret, _secrets.Secrets["git/cloudflare-access/git.example.com:443"]);
        Assert.Equal(Secret, source.ReadCloudflareAccess(settings)!.ClientSecret);
        Assert.Equal(Secret, source.ReadCloudflareAccess(Settings("https://git.example.com:443/sub"))!.ClientSecret);
        Assert.Null(source.ReadCloudflareAccess(Settings("https://git.example.com:8443")));
        Assert.Null(source.ReadCloudflareAccess(Settings("https://other.example.com")));
        Assert.Null(source.ReadCloudflareAccess(Settings("http://git.example.com:443")));
        Assert.Null(source.ReadCloudflareAccess(new GitWidgetSettings { ServerUrl = "https://git.example.com" }));
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(_store.Load<GitWidgetSettings>("git")));

        source.RemoveToken(settings);

        Assert.Empty(_secrets.Secrets);
    }

    [Fact]
    public async Task TheSettingsPage_KeepsASecretThatProvedItself()
    {
        var factory = new FakeGitProviderFactory();
        var page = CreatePage(factory);
        page.ServerUrl = "https://git.example.com";
        page.CloudflareClientId = ClientId;
        _secrets.Write("git/gitlab/git.example.com", Token);
        page.CloudflareSecret = Secret;
        factory.Providers[GitProviderKind.GitLab].Failure = new GitProviderException(GitFailureKind.Other, "Blocked.");

        await page.TestConnectionCommand.ExecuteAsync(null);

        Assert.Equal(["git/gitlab/git.example.com"], _secrets.Secrets.Keys);
        Assert.Equal(Secret, factory.CloudflareAccesses[^1]!.ClientSecret);

        factory.Providers[GitProviderKind.GitLab].Failure = null;
        await page.TestConnectionCommand.ExecuteAsync(null);

        Assert.Equal(Secret, _secrets.Secrets["git/cloudflare-access/git.example.com:443"]);
        Assert.True(page.HasStoredCloudflareSecret);
        Assert.True(page.ShowStoredCloudflareSecretPlaceholder);
        Assert.Empty(page.CloudflareSecret);
        Assert.Equal(ClientId, _store.Load<GitWidgetSettings>("git").CloudflareAccessClientId);

        page.RemoveCloudflareSecretCommand.Execute(null);

        Assert.Equal(["git/gitlab/git.example.com"], _secrets.Secrets.Keys);
        Assert.False(page.HasStoredCloudflareSecret);
    }

    [Fact]
    public async Task TheSettingsPage_NeverTakesASecretToAnotherServer()
    {
        var factory = new FakeGitProviderFactory();
        _secrets.Write("git/cloudflare-access/git.example.com:443", Secret);
        var page = CreatePage(factory);
        page.CloudflareClientId = ClientId;
        page.ServerUrl = "https://git.example.com";
        Assert.True(page.HasStoredCloudflareSecret);
        Assert.Equal("Sent over HTTPS to git.example.com:443 only.", page.CloudflareServerHint);
        page.CloudflareSecret = "typed-for-the-first-server";

        page.ServerUrl = "https://other.example.com";
        _secrets.Write("git/gitlab/other.example.com", Token);
        await page.TestConnectionCommand.ExecuteAsync(null);

        Assert.Empty(page.CloudflareSecret);
        Assert.False(page.HasStoredCloudflareSecret);
        Assert.Null(factory.CloudflareAccesses[^1]);
        Assert.False(_secrets.Secrets.ContainsKey("git/cloudflare-access/other.example.com:443"));
    }

    [Fact]
    public async Task TheSettingsPage_AsksForTheClientIdThatBelongsToASecret()
    {
        var factory = new FakeGitProviderFactory();
        var page = CreatePage(factory);
        _secrets.Write("git/gitlab/gitlab.com", Token);
        page.CloudflareSecret = Secret;

        await page.TestConnectionCommand.ExecuteAsync(null);

        Assert.Equal("Enter the Cloudflare Access client id too.", page.ConnectionStatus);
        Assert.Empty(factory.Tokens);
        Assert.Equal(["git/gitlab/gitlab.com"], _secrets.Secrets.Keys);
    }

    private GitSettingsPageViewModel CreatePage(IGitProviderFactory factory) => new(new GitSettingsSource(_store, _secrets), factory);

    private sealed class MemorySettingsStore : Meerkat.Abstractions.IWidgetSettingsStore
    {
        private GitWidgetSettings _settings = new();

        public T Load<T>(string widgetId)
            where T : class, new() => (T)(object)_settings;

        public void Save<T>(string widgetId, T settings)
            where T : class => _settings = (GitWidgetSettings)(object)settings;
    }
}

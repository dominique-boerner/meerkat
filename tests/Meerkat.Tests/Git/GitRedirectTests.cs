using System.Net;
using System.Net.Sockets;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Tests.Git;

/// <summary>Requests of the Git widget stay with the server the user configured, whatever that one answers.</summary>
public sealed class GitRedirectTests
{
    private const string Token = "glpat-token";

    private readonly RecordingGitServer _server = new();

    private static GitWidgetSettings Settings(string url = "https://git.example.com") => new() { ServerUrl = url };

    private IGitProvider CreateProvider() => new GitProviderFactory(() => _server).Create(Settings(), Token)!;

    [Theory]
    [InlineData("https://other.example.net/api/v4/user")]
    [InlineData("https://git.example.com:8443/api/v4/user")]
    [InlineData("http://git.example.com/api/v4/user")]
    [InlineData("//other.example.net/api/v4/user")]
    public async Task ARedirectToAnotherServer_IsNotFollowed(string location)
    {
        _server.Answer = _ => RecordingGitServer.Redirect(HttpStatusCode.TemporaryRedirect, location);
        using var provider = CreateProvider();

        var exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetUserNameAsync(CancellationToken.None));

        Assert.Contains("was not followed", exception.Message);
        Assert.DoesNotContain("/api/v4", exception.Message);
        Assert.Single(_server.Requests);
    }

    [Fact]
    public async Task ARedirectWithinTheServer_IsFollowed()
    {
        _server.Answer = request => request.RequestUri!.AbsolutePath == "/api/v4/user"
            ? RecordingGitServer.Redirect(HttpStatusCode.MovedPermanently, "/api/v4/moved")
            : RecordingGitServer.Json("""{"username":"dev"}""");
        using var provider = CreateProvider();

        Assert.Equal("dev", await provider.GetUserNameAsync(CancellationToken.None));
        Assert.Equal("https://git.example.com/api/v4/moved", _server.Requests[1].Url);
        Assert.Equal(Token, _server.Requests[1].Headers["PRIVATE-TOKEN"]);
    }

    [Fact]
    public async Task ARedirectInCircles_Ends()
    {
        _server.Answer = _ => RecordingGitServer.Redirect(HttpStatusCode.Found, "/api/v4/user");
        using var provider = CreateProvider();

        await Assert.ThrowsAsync<GitProviderException>(() => provider.GetUserNameAsync(CancellationToken.None));

        Assert.Equal(6, _server.Requests.Count);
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
        using var provider = LoopbackServer.CreateFactory(certificate).Create(Settings($"https://127.0.0.1:{port}"), Token)!;

        var exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetUserNameAsync(CancellationToken.None));

        Assert.Contains($"127.0.0.1:{otherPort}", exception.Message);
        Assert.Contains($"PRIVATE-TOKEN: {Token}", await request);
        Assert.False(elsewhere.Pending());
    }
}

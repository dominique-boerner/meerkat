using System.Net;
using System.Net.Http;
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

    // GitHub keeps the log of a job on another server and GitLab may do so too.
    [Theory]
    [InlineData(GitProviderKind.GitHub)]
    [InlineData(GitProviderKind.GitLab)]
    public async Task ALogThatLiesElsewhere_IsLoadedWithoutTheToken(GitProviderKind kind)
    {
        _server.Answer = request => LogServer(request, "https://logs.example.net/job/1?signature=abc");
        using var provider = CreateProvider(kind);

        var job = Assert.Single(await provider.GetFailedJobsAsync(Run(), CancellationToken.None));

        Assert.Equal("boom", job.Log);
        var (url, headers) = _server.Requests[^1];
        Assert.Equal("https://logs.example.net/job/1?signature=abc", url);
        Assert.Equal(["User-Agent"], headers.Keys);
    }

    [Fact]
    public async Task ALogThatLiesElsewhere_GetsNoServiceTokenOfCloudflareEither()
    {
        _server.Answer = request => LogServer(request, "https://logs.example.net/job/1");
        using var provider = new GitProviderFactory(() => _server).Create(
            new GitWidgetSettings { Provider = GitProviderKind.GitLab, ServerUrl = "https://git.example.com" },
            Token,
            new CloudflareAccessCredentials("id.access", "service-secret"))!;

        await provider.GetFailedJobsAsync(Run(), CancellationToken.None);

        Assert.Contains("CF-Access-Client-Secret", _server.Requests[0].Headers.Keys);
        Assert.Equal(["User-Agent"], _server.Requests[^1].Headers.Keys);
    }

    [Fact]
    public async Task ALogThatLiesBehindPlainHttp_IsNotLoaded()
    {
        _server.Answer = request => LogServer(request, "http://logs.example.net/job/1");
        using var provider = CreateProvider(GitProviderKind.GitHub);

        // Said of the job whose log it is, so that the logs of the others are still read.
        var job = Assert.Single(await provider.GetFailedJobsAsync(Run(), CancellationToken.None));

        Assert.Equal(string.Empty, job.Log);
        Assert.StartsWith("Its log could not be read: ", job.Note);
        Assert.Contains("was not followed", job.Note);
        Assert.DoesNotContain(_server.Requests, request => request.Url.Contains("logs.example.net", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALogTheOtherServerRefuses_SaysNothingAboutTheToken()
    {
        _server.Answer = request => request.RequestUri!.Host == "logs.example.net"
            ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
            : LogServer(request, "https://logs.example.net/job/1");
        using var provider = CreateProvider(GitProviderKind.GitHub);

        // Not a failure of the widget's sign-in: the widget goes on, and the job says what is missing.
        var job = Assert.Single(await provider.GetFailedJobsAsync(Run(), CancellationToken.None));

        Assert.Equal("Its log could not be read: logs.example.net responded with 401.", job.Note);
    }

    private IGitProvider CreateProvider(GitProviderKind kind) =>
        new GitProviderFactory(() => _server).Create(new GitWidgetSettings { Provider = kind, ServerUrl = "https://git.example.com" }, Token)!;

    private static PipelineRun Run() => new(
        new GitProject("7", "shop/shop-core"), "102", "#102", "main", null, PipelineStatus.Failed,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "https://git.example.com/p/102");

    // One failed job, whose log is somewhere else.
    private static HttpResponseMessage LogServer(HttpRequestMessage request, string logAt)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.RequestUri.Host == "logs.example.net")
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("boom\n") };
        }

        if (path.EndsWith("/trace", StringComparison.Ordinal) || path.EndsWith("/logs", StringComparison.Ordinal))
        {
            return RecordingGitServer.Redirect(HttpStatusCode.Found, logAt);
        }

        // No job of the pipeline starts another one.
        if (path.EndsWith("/bridges", StringComparison.Ordinal))
        {
            return RecordingGitServer.Json("[]");
        }

        return RecordingGitServer.Json(path.Contains("/actions/", StringComparison.Ordinal)
            ? """{"jobs":[{"id":503,"name":"build","status":"completed","conclusion":"failure"}]}"""
            : """[{"id":503,"stage":"build","name":"image","status":"failed"}]""");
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

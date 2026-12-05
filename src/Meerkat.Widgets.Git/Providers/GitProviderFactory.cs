using System.Net.Http;
using System.Net.Http.Headers;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Widgets.Git.Providers;

public sealed class GitProviderFactory : IGitProviderFactory
{
    public const string DemoEnvironmentVariable = "MEERKAT_GIT_DEMO";

    private const string GitHubHost = "github.com";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    private readonly Func<HttpMessageHandler> _createHandler;

    public GitProviderFactory()
        : this(CreateHandler)
    {
    }

    /// <param name="createHandler">Sends the requests of one provider; <see cref="CreateHandler"/> but for tests.</param>
    public GitProviderFactory(Func<HttpMessageHandler> createHandler) => _createHandler = createHandler;

    /// <summary>A handler that leaves redirects to the client of the API, which stays with the configured server.</summary>
    public static SocketsHttpHandler CreateHandler() => new() { AllowAutoRedirect = false };

    public IGitProvider? Create(GitWidgetSettings settings, string? token, CloudflareAccessCredentials? cloudflareAccess = null)
    {
        if (Environment.GetEnvironmentVariable(DemoEnvironmentVariable) == "1")
        {
            return new DemoGitProvider(settings.Provider);
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        // The token travels in a request header, so plain http would expose it on the network.
        if (!Uri.TryCreate(settings.ServerUrl, UriKind.Absolute, out var serverUrl) || serverUrl.Scheme != Uri.UriSchemeHttps)
        {
            throw new GitProviderException(GitFailureKind.Other, "The server URL must start with https://.");
        }

        var client = CreateClient();

        // For logs that lie on another server: it is given neither token.
        var downloads = CreateClient();

        if (settings.Provider == GitProviderKind.GitLab)
        {
            client.BaseAddress = new Uri(serverUrl, "/api/v4/");
            client.DefaultRequestHeaders.Add("PRIVATE-TOKEN", token.Trim());
            AddCloudflareAccess(client, serverUrl, cloudflareAccess);
            return new GitLabProvider(client, serverUrl, downloads);
        }

        // github.com serves its API from a separate host; GitHub Enterprise Server serves it below /api/v3.
        client.BaseAddress = string.Equals(serverUrl.Host, GitHubHost, StringComparison.OrdinalIgnoreCase)
            ? new Uri("https://api.github.com/")
            : new Uri(serverUrl, "/api/v3/");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        AddCloudflareAccess(client, serverUrl, cloudflareAccess);
        return new GitHubProvider(client, serverUrl, downloads);
    }

    private HttpClient CreateClient()
    {
        var client = new HttpClient(_createHandler()) { Timeout = RequestTimeout };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Meerkat", "1.0"));
        return client;
    }

    // The service token belongs to the configured server, so it stays away from an API on another host,
    // as that of github.com is.
    private static void AddCloudflareAccess(HttpClient client, Uri serverUrl, CloudflareAccessCredentials? cloudflareAccess)
    {
        if (cloudflareAccess is not null
            && client.BaseAddress!.Port == serverUrl.Port
            && string.Equals(client.BaseAddress.Host, serverUrl.Host, StringComparison.OrdinalIgnoreCase))
        {
            CloudflareAccess.AddTo(client, cloudflareAccess);
        }
    }
}

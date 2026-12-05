using System.Net;
using System.Net.Http;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>
/// The service token of a server behind Cloudflare Access. A class rather than a record, so that nothing
/// prints the secret by printing the object.
/// </summary>
public sealed class CloudflareAccessCredentials(string clientId, string clientSecret)
{
    public string ClientId { get; } = clientId;

    public string ClientSecret { get; } = clientSecret;
}

/// <summary>What Cloudflare Access needs in a request, and how its refusals are told from those of the server.</summary>
internal static class CloudflareAccess
{
    public const string ClientIdHeader = "CF-Access-Client-Id";
    public const string ClientSecretHeader = "CF-Access-Client-Secret";
    public const string BlockedMessage = "Blocked by Cloudflare Access: check the service token.";

    private const string LoginDomain = ".cloudflareaccess.com";
    private const string LoginPath = "/cdn-cgi/access/";

    /// <summary>Adds the service token to every request of the client, which must talk to one server only.</summary>
    public static void AddTo(HttpClient client, CloudflareAccessCredentials credentials)
    {
        var clientId = credentials.ClientId.Trim();
        var clientSecret = credentials.ClientSecret.Trim();

        // Checked here, so that no exception of the HTTP client gets a chance to quote the secret.
        if (!IsHeaderValue(clientId) || !IsHeaderValue(clientSecret))
        {
            throw new GitProviderException(
                GitFailureKind.Other,
                "The Cloudflare Access client id or client secret contains characters that cannot be sent.");
        }

        client.DefaultRequestHeaders.Add(ClientIdHeader, clientId);
        client.DefaultRequestHeaders.Add(ClientSecretHeader, clientSecret);
    }

    /// <summary>Where Access sends a request that does not carry a valid service token.</summary>
    public static bool IsLoginRedirect(Uri location) =>
        location.Host.EndsWith(LoginDomain, StringComparison.OrdinalIgnoreCase)
        || location.AbsolutePath.StartsWith(LoginPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Some policies answer with an error page instead of sending to the login page. The API of a Git server
    /// answers in JSON, so an HTML page from Cloudflare is not its own.
    /// </summary>
    public static bool IsBlockPage(HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
        && string.Equals(response.Content.Headers.ContentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase)
        && (response.Headers.Contains("cf-access-domain")
            || response.Headers.Contains("cf-access-aud")
            || response.Headers.Server.ToString().Contains("cloudflare", StringComparison.OrdinalIgnoreCase));

    // Visible ASCII: what both parts of a service token consist of.
    private static bool IsHeaderValue(string value) => value.Length > 0 && value.All(character => character is > ' ' and <= '~');
}

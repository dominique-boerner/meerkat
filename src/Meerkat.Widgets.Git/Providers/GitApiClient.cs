using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>Sends API requests and translates transport and HTTP failures into <see cref="GitProviderException"/>.</summary>
/// <param name="downloads">
/// Fetches files that lie on another server, such as the log of a job. It has to carry no credentials and
/// must not follow redirects; without it, such a redirect is not followed either.
/// </param>
internal sealed class GitApiClient(HttpClient client, string providerName, HttpClient? downloads = null)
{
    private const int MaxRedirects = 5;

    public async Task<JsonDocument> GetAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, relativeUrl, cancellationToken).ConfigureAwait(false);
        try
        {
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            throw new GitProviderException(GitFailureKind.Other, $"{providerName} sent an unreadable response: {exception.Message}");
        }
    }

    /// <summary>
    /// Returns what the address answers as text, for what is no JSON, such as the log of a job. Such a file
    /// may lie on another server, which is then asked without anything the configured one is given.
    /// </summary>
    public async Task<string> GetTextAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, relativeUrl, cancellationToken, isDownload: true).ConfigureAwait(false);
        try
        {
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new GitProviderException(GitFailureKind.Unreachable, exception.Message);
        }
    }

    public async Task PostAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, relativeUrl, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Like <see cref="GetAsync"/>, but returns null where the server says there is no such thing.</summary>
    public async Task<JsonDocument?> FindAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        try
        {
            return await GetAsync(relativeUrl, cancellationToken).ConfigureAwait(false);
        }
        catch (GitProviderException exception) when (exception.Status == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string relativeUrl,
        CancellationToken cancellationToken,
        bool isDownload = false)
    {
        var target = new Uri(client.BaseAddress!, relativeUrl);
        var response = await SendOnceAsync(client, method, target, cancellationToken).ConfigureAwait(false);

        // Redirects are followed here, one at a time, and only within the configured server.
        for (var redirects = 0; IsRedirect(response.StatusCode); redirects++)
        {
            using (response)
            {
                if (isDownload && downloads is not null && FindFileElsewhere(target, response) is { } file)
                {
                    return await DownloadAsync(downloads, file, cancellationToken).ConfigureAwait(false);
                }

                target = GetRedirectTarget(method, target, response, redirects);
            }

            response = await SendOnceAsync(client, method, target, cancellationToken).ConfigureAwait(false);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (CloudflareAccess.IsBlockPage(response))
            {
                throw new GitProviderException(GitFailureKind.Other, CloudflareAccess.BlockedMessage);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new GitProviderException(GitFailureKind.Unauthorized, $"{providerName} responded with {status}.");
            }

            if (IsRateLimited(response))
            {
                throw new GitProviderException(
                    GitFailureKind.RateLimited,
                    $"{providerName} responded with {status}.",
                    GetRetryTime(response));
            }

            throw new GitProviderException(
                GitFailureKind.Other,
                response.StatusCode == HttpStatusCode.Forbidden
                    ? $"{providerName} responded with 403. The access token may lack the required scope."
                    : $"{providerName} responded with {status}.") { Status = response.StatusCode };
        }
    }

    private async Task<HttpResponseMessage> SendOnceAsync(
        HttpClient sender,
        HttpMethod method,
        Uri target,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, target);
            return await sender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new GitProviderException(GitFailureKind.Unreachable, exception.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GitProviderException(GitFailureKind.Unreachable, "The request timed out.");
        }
    }

    /// <summary>Returns where a redirect leads if that is another server that is reached over https.</summary>
    private static Uri? FindFileElsewhere(Uri target, HttpResponseMessage response) =>
        response.Headers.Location is { } header
        && new Uri(target, header) is { } location
        && location.Scheme == Uri.UriSchemeHttps
        && !string.Equals(location.Authority, target.Authority, StringComparison.OrdinalIgnoreCase)
            ? location
            : null;

    // The answer of that server says nothing about the access token, which it never saw.
    private async Task<HttpResponseMessage> DownloadAsync(HttpClient sender, Uri file, CancellationToken cancellationToken)
    {
        var response = await SendOnceAsync(sender, HttpMethod.Get, file, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            throw new GitProviderException(GitFailureKind.Other, $"{file.Authority} responded with {(int)response.StatusCode}.");
        }
    }

    /// <summary>
    /// Returns where to go on, which is only ever the same server: GitHub sends requests for a renamed
    /// repository on like that. Everything else ends the request here.
    /// </summary>
    private Uri GetRedirectTarget(HttpMethod method, Uri target, HttpResponseMessage response, int redirects)
    {
        var status = (int)response.StatusCode;
        if (response.Headers.Location is not { } header)
        {
            throw new GitProviderException(GitFailureKind.Other, $"{providerName} responded with {status}.");
        }

        var location = new Uri(target, header);
        if (CloudflareAccess.IsLoginRedirect(location))
        {
            throw new GitProviderException(GitFailureKind.Other, CloudflareAccess.BlockedMessage);
        }

        var isSameServer = location.Scheme == target.Scheme
            && location.Port == target.Port
            && string.Equals(location.Host, target.Host, StringComparison.OrdinalIgnoreCase);
        var keepsMethod = method == HttpMethod.Get
            || response.StatusCode is HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
        if (!isSameServer || !keepsMethod || redirects >= MaxRedirects)
        {
            // Only the server is named: the rest of the address can hold things that belong in no message.
            throw new GitProviderException(
                GitFailureKind.Other,
                $"{providerName} redirected to {location.Authority}, which was not followed. Check the server URL.");
        }

        return location;
    }

    private static bool IsRedirect(HttpStatusCode status) => status is
        HttpStatusCode.MovedPermanently
        or HttpStatusCode.Found
        or HttpStatusCode.SeeOther
        or HttpStatusCode.TemporaryRedirect
        or HttpStatusCode.PermanentRedirect;

    private static bool IsRateLimited(HttpResponseMessage response) =>
        response.StatusCode == HttpStatusCode.TooManyRequests
        || (response.StatusCode == HttpStatusCode.Forbidden && GetHeader(response, "x-ratelimit-remaining") == "0");

    private static DateTimeOffset? GetRetryTime(HttpResponseMessage response)
    {
        // GitHub reports the reset time as Unix seconds, GitLab and others as a delay.
        if (long.TryParse(GetHeader(response, "x-ratelimit-reset"), NumberStyles.None, CultureInfo.InvariantCulture, out var reset))
        {
            return DateTimeOffset.FromUnixTimeSeconds(reset);
        }

        return response.Headers.RetryAfter?.Delta is { } delay ? DateTimeOffset.UtcNow + delay : null;
    }

    private static string? GetHeader(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;
}

internal static class JsonElementExtensions
{
    public static string GetText(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? string.Empty,
                JsonValueKind.Number => value.GetRawText(),
                _ => string.Empty,
            }
            : string.Empty;

    public static DateTimeOffset? GetTime(this JsonElement element, string property) =>
        DateTimeOffset.TryParse(
            element.GetText(property),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var time)
            ? time
            : null;

    public static JsonElement GetObject(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) ? value : default;

    public static IEnumerable<JsonElement> Items(this JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : [];
}

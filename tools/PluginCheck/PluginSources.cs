using System.Net;
using System.Net.Http.Headers;

namespace Meerkat.PluginCheck;

/// <summary>What the check asks of the network: the download of an entry, and whether a tag exists.</summary>
public interface IPluginSources
{
    /// <summary>The bytes at the address. Fails for more than <paramref name="maxBytes"/>.</summary>
    Task<byte[]> DownloadAsync(Uri url, int maxBytes, CancellationToken cancellationToken);

    /// <summary>True if the repository on GitHub has the tag.</summary>
    Task<bool> TagExistsAsync(string owner, string repository, string tag, CancellationToken cancellationToken);
}

/// <param name="token">Sent to the API of GitHub, which answers few questions of somebody it does not know; null sends none.</param>
public sealed class WebPluginSources(string? token = null, HttpMessageHandler? handler = null) : IPluginSources, IDisposable
{
    private readonly HttpClient _client = Create(handler);

    public async Task<byte[]> DownloadAsync(Uri url, int maxBytes, CancellationToken cancellationToken)
    {
        using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > maxBytes)
        {
            throw new InvalidDataException($"It is larger than {maxBytes / (1024 * 1024)} MB, which is what Meerkat fetches at most.");
        }

        // Counted as it arrives: what a server says about the length is not what it has to send.
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (memory.Length + read > maxBytes)
            {
                throw new InvalidDataException($"It is larger than {maxBytes / (1024 * 1024)} MB, which is what Meerkat fetches at most.");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    public async Task<bool> TagExistsAsync(string owner, string repository, string tag, CancellationToken cancellationToken)
    {
        var address = $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}/git/ref/tags/{Uri.EscapeDataString(tag)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (token is { Length: > 0 })
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public void Dispose() => _client.Dispose();

    private static HttpClient Create(HttpMessageHandler? handler)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler);
        client.Timeout = TimeSpan.FromMinutes(2);

        // The API of GitHub turns away a request without a user agent.
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Meerkat-PluginCheck", "1.0"));
        return client;
    }
}

using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Xml;
using System.Xml.Linq;

namespace Meerkat.App.Plugins;

/// <summary>
/// The list of plugins the website of Meerkat publishes, built from the registry in its repository.
/// It names plugins and links to them, and for some what to fetch to install them.
/// </summary>
public static class PluginList
{
    public const string Url = "https://dominique-boerner.github.io/meerkat/registry/PluginList.xml";

    /// <summary>More than the list will hold for a long time, and little enough to read whatever answers instead.</summary>
    public const int MaxCharacters = 2_000_000;

    /// <summary>
    /// Reads the list. An entry that lacks something or links to anything but a website is left out
    /// rather than shown half: the list comes from the network, so nothing in it is taken on trust.
    /// Elements this version does not know are ignored, so the list may gain some.
    /// </summary>
    /// <returns>The entries, each with a repository, at least one platform and the version of the contracts.</returns>
    /// <exception cref="FormatException">What was read is not a list of plugins.</exception>
    public static IReadOnlyList<PluginDescription> Parse(string xml)
    {
        XDocument document;
        try
        {
            // No document type, and nothing is fetched while it is read.
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxCharacters,
            });
            document = XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new FormatException("What was read is not a list of plugins.", exception);
        }

        if (document.Root?.Name != PluginDescription.Namespace + "Plugins")
        {
            throw new FormatException("What was read is not a list of plugins.");
        }

        var plugins = new List<PluginDescription>();
        foreach (var element in document.Root.Elements(PluginDescription.Namespace + "Plugin"))
        {
            if (PluginDescription.Read(element) is { Repository: not null, Platforms.Count: > 0, Contracts: not null } plugin
                && !plugins.Any(known => string.Equals(known.Id, plugin.Id, StringComparison.OrdinalIgnoreCase)))
            {
                plugins.Add(plugin);
            }
        }

        return plugins;
    }
}

/// <summary>Where the list of plugins comes from.</summary>
public interface IPluginListSource
{
    /// <summary>The list as it is published right now, as text.</summary>
    /// <exception cref="HttpRequestException">The website could not be reached or did not answer with the list.</exception>
    Task<string> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Keeps the list as it was read last, so that it is there again without asking the website anew.
/// </summary>
public interface IPluginListStore
{
    /// <summary>The list as it was kept and when it was read; null if none was kept or it cannot be read.</summary>
    (string Text, DateTimeOffset ReadAt)? Load();

    /// <summary>Keeps the list. That it could not be kept is nothing the user has to hear about.</summary>
    void Save(string text);
}

/// <param name="filePath">The file the list is kept in.</param>
public sealed class FilePluginListStore(string filePath) : IPluginListStore
{
    public (string Text, DateTimeOffset ReadAt)? Load()
    {
        try
        {
            var file = new FileInfo(filePath);
            if (!file.Exists || file.Length > PluginList.MaxCharacters * 4L)
            {
                return null;
            }

            return (File.ReadAllText(filePath), new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath, text);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The list is read again the next time it is asked for.
        }
    }
}

/// <param name="handler">Answers the requests in place of the network; left out everywhere but in tests.</param>
public sealed class WebPluginListSource(HttpMessageHandler? handler = null) : IPluginListSource, IDisposable
{
    private readonly HttpClient _client = CreateClient(handler);

    public async Task<string> ReadAsync(CancellationToken cancellationToken)
    {
        using var response = await _client.GetAsync(PluginList.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _client.Dispose();

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler);
        client.Timeout = TimeSpan.FromSeconds(20);

        // Whatever answers is read into memory, so it may not be more than a list is.
        client.MaxResponseContentBufferSize = PluginList.MaxCharacters * 2L;
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Meerkat", "1.0"));
        return client;
    }
}

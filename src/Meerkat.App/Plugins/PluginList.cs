using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Xml;
using System.Xml.Linq;

namespace Meerkat.App.Plugins;

/// <summary>A plugin as the registry lists it: what its author says about it, and where its source is.</summary>
/// <param name="Id">The name of its assembly, and so of the folder it is installed into.</param>
/// <param name="Platforms">Where its author ran it: "windows", "linux" or both.</param>
/// <param name="Contracts">The major version of the contracts it is built against.</param>
public sealed record ListedPlugin(string Id, string Name, string Author, string Description, Uri Repository, IReadOnlyList<string> Platforms, int Contracts);

/// <summary>
/// The list of plugins the website of Meerkat publishes, built from the registry in its repository.
/// It names plugins and links to them; nothing is installed from it.
/// </summary>
public static class PluginList
{
    public const string Url = "https://dominique-boerner.github.io/meerkat/registry/PluginList.xml";

    /// <summary>More than the list will hold for a long time, and little enough to read whatever answers instead.</summary>
    public const int MaxCharacters = 2_000_000;

    private static readonly XNamespace Namespace = "https://dominique-boerner.github.io/meerkat/registry/1";

    /// <summary>
    /// Reads the list. An entry that lacks something or links to anything but a website is left out
    /// rather than shown half: the list comes from the network, so nothing in it is taken on trust.
    /// Elements this version does not know are ignored, so the list may gain some.
    /// </summary>
    /// <exception cref="FormatException">What was read is not a list of plugins.</exception>
    public static IReadOnlyList<ListedPlugin> Parse(string xml)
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

        if (document.Root?.Name != Namespace + "Plugins")
        {
            throw new FormatException("What was read is not a list of plugins.");
        }

        var plugins = new List<ListedPlugin>();
        foreach (var element in document.Root.Elements(Namespace + "Plugin"))
        {
            var id = Text(element, "Id");
            var name = Text(element, "Name");
            var author = Text(element, "Author");
            var description = Text(element, "Description");
            var platforms = element.Element(Namespace + "Platforms")?.Elements(Namespace + "Platform")
                .Select(platform => platform.Value.Trim())
                .Where(platform => platform.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList() ?? [];
            if (id is null || name is null || author is null || description is null || platforms.Count == 0
                || !Uri.TryCreate(Text(element, "Repository"), UriKind.Absolute, out var repository) || repository.Scheme != Uri.UriSchemeHttps
                || !int.TryParse(Text(element, "Contracts"), NumberStyles.None, CultureInfo.InvariantCulture, out var contracts)
                || plugins.Any(known => string.Equals(known.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            plugins.Add(new ListedPlugin(id, name, author, description, repository, platforms, contracts));
        }

        return plugins;
    }

    // One line, whatever the list holds: a name is shown as a name.
    private static string? Text(XElement plugin, string name) =>
        plugin.Element(Namespace + name)?.Value is { } value && string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is { Length: > 0 } line
            ? line
            : null;
}

/// <summary>Where the list of plugins comes from.</summary>
public interface IPluginListSource
{
    /// <summary>The list as it is published right now, as text.</summary>
    /// <exception cref="HttpRequestException">The website could not be reached or did not answer with the list.</exception>
    Task<string> ReadAsync(CancellationToken cancellationToken);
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

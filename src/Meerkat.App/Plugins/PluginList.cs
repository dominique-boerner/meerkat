using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Meerkat.App.Settings;

namespace Meerkat.App.Plugins;

/// <summary>
/// The list of plugins the website of Meerkat publishes, built from the registry in its repository.
/// It names plugins and links to them, and for some what to fetch to install them.
/// </summary>
public static class PluginList
{
    public const string Url = "https://dominique-boerner.github.io/meerkat/registry/PluginList.xml";

    /// <summary>The list of Meerkat, which is read unless it is switched off.</summary>
    public static Uri Address { get; } = new(Url);

    /// <summary>
    /// Reads what the user gave as the address of a list of their own. It has to be a whole address
    /// over https, as a download has to be: what is installed from a list runs with the user's permissions.
    /// </summary>
    public static bool TryAddress(string? text, out Uri address)
    {
        if (Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var read) && read.Scheme == Uri.UriSchemeHttps && read.Host.Length > 0)
        {
            address = read;
            return true;
        }

        address = Address;
        return false;
    }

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

/// <summary>
/// The lists the page of the plugins reads: the one of Meerkat, unless it is switched off, and the
/// ones a team added for plugins of its own.
/// </summary>
/// <param name="UsePublic">False if the list of Meerkat is left out.</param>
/// <param name="Further">The addresses of the lists that were added, in the order they were added.</param>
/// <param name="Off">The ones of them that are left out for now, without being removed.</param>
public sealed record PluginListChoice(bool UsePublic, IReadOnlyList<string> Further, IReadOnlyList<string>? Off = null)
{
    /// <summary>The list of Meerkat and no other, which is what Meerkat starts with.</summary>
    public static PluginListChoice Default { get; } = new(true, []);

    /// <summary>
    /// True if the lists are read without a click, to keep the plugins that were installed from them
    /// up to date. False until the user switches it on.
    /// </summary>
    public bool KeepUpToDate { get; init; }

    /// <summary>The ones of <see cref="Further"/> that take part in that. The list of Meerkat always does.</summary>
    public IReadOnlyList<string> KeptUpToDate { get; init; } = [];

    /// <summary>What the settings say about the lists.</summary>
    public static PluginListChoice Of(OverlaySettings settings) =>
        new(settings.UsePublicPluginList, [.. settings.PluginLists], [.. settings.PluginListsOff])
        {
            KeepUpToDate = settings.KeepPluginsUpToDate,
            KeptUpToDate = [.. settings.PluginListsKeptUpToDate],
        };

    /// <summary>
    /// The lists that are read without a click: none unless that is switched on, then the list of
    /// Meerkat and, of the lists that were added, the ones the user named for it. A list that is
    /// switched off is not read this way either.
    /// </summary>
    public IReadOnlyList<Uri> ReadByItself()
    {
        if (!KeepUpToDate)
        {
            return [];
        }

        var named = KeptUpToDate.Select(text => PluginList.TryAddress(text, out var address) ? address : null).ToList();
        return [.. Addresses().Where(address => address == PluginList.Address || named.Contains(address))];
    }

    /// <summary>The lists to read, the one of Meerkat first: the ones that are not switched off.</summary>
    public IReadOnlyList<Uri> Addresses()
    {
        var off = (Off ?? []).Select(text => PluginList.TryAddress(text, out var address) ? address : null).ToList();
        return [.. (UsePublic ? new[] { PluginList.Address } : []).Concat(Added().Where(address => !off.Contains(address)))];
    }

    /// <summary>
    /// The lists that were added, switched off or not. What is no address of a list is left out, and
    /// so is one that is named twice: the settings are a file anybody may have written.
    /// </summary>
    public IReadOnlyList<Uri> Added()
    {
        var addresses = new List<Uri>();
        foreach (var text in Further)
        {
            if (PluginList.TryAddress(text, out var address) && address != PluginList.Address && !addresses.Contains(address))
            {
                addresses.Add(address);
            }
        }

        return addresses;
    }
}

/// <summary>Where a list of plugins comes from.</summary>
public interface IPluginListSource
{
    /// <summary>The list as it is published at the address right now, as text.</summary>
    /// <param name="token">The access token to sign in with; null where the list is read without one.</param>
    /// <exception cref="HttpRequestException">The website could not be reached or did not answer with the list.</exception>
    Task<string> ReadAsync(Uri address, string? token, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps each list as it was read last, so that it is there again without asking the website anew.
/// </summary>
public interface IPluginListStore
{
    /// <summary>The list of the address as it was kept and when it was read; null if none was kept or it cannot be read.</summary>
    (string Text, DateTimeOffset ReadAt)? Load(Uri address);

    /// <summary>Keeps the list. That it could not be kept is nothing the user has to hear about.</summary>
    void Save(Uri address, string text);

    /// <summary>Drops what was kept of a list that is not read any more.</summary>
    void Forget(Uri address);
}

/// <param name="filePath">The file the list of Meerkat is kept in. Every other list has a file next to it.</param>
public sealed class FilePluginListStore(string filePath) : IPluginListStore
{
    public (string Text, DateTimeOffset ReadAt)? Load(Uri address)
    {
        try
        {
            var file = new FileInfo(FileOf(address));
            if (!file.Exists || file.Length > PluginList.MaxCharacters * 4L)
            {
                return null;
            }

            return (File.ReadAllText(file.FullName), new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(Uri address, string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(FileOf(address), text);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The list is read again the next time it is asked for.
        }
    }

    public void Forget(Uri address)
    {
        try
        {
            File.Delete(FileOf(address));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It is left behind; nothing reads it any more.
        }
    }

    // An address is nothing to name a file by, so a list that was added is named by what the address hashes to.
    private string FileOf(Uri address)
    {
        if (address == PluginList.Address)
        {
            return filePath;
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address.AbsoluteUri)))[..16];
        return Path.Combine(
            Path.GetDirectoryName(filePath)!,
            $"{Path.GetFileNameWithoutExtension(filePath)}-{hash}{Path.GetExtension(filePath)}");
    }
}

/// <param name="handler">Answers the requests in place of the network; left out everywhere but in tests.</param>
public sealed class WebPluginListSource(HttpMessageHandler? handler = null) : IPluginListSource, IDisposable
{
    private readonly HttpClient _client = CreateClient(handler);

    public async Task<string> ReadAsync(Uri address, string? token, CancellationToken cancellationToken)
    {
        if (address.Scheme != Uri.UriSchemeHttps)
        {
            throw new HttpRequestException("A list of plugins is only read over https.");
        }

        using var request = PluginListTokens.Request(address, token);
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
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

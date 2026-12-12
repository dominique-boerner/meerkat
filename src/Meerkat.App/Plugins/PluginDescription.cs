using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Meerkat.Platform.Plugins;

namespace Meerkat.App.Plugins;

/// <summary>
/// What the author of a plugin says about it: the entry of the registry, which a plugin may also
/// bring along in its folder, so that Meerkat can name it without asking anybody.
/// </summary>
/// <param name="Id">The name of its assembly, and so of the folder it is installed into.</param>
/// <param name="Repository">Where its source is; null where the author named none, or anything but a website.</param>
/// <param name="Platforms">Where its author ran it: "windows", "linux", "macos" or several; empty where that is not said.</param>
/// <param name="Contracts">The major version of the contracts it is built against; null where that is not said.</param>
/// <summary>What Meerkat fetches to install a plugin, and what it has to be.</summary>
/// <param name="Url">A zip with the files of the plugin at its top.</param>
/// <param name="Sha256">The SHA-256 of that zip, in lower case.</param>
public sealed record PluginDownload(Uri Url, string Sha256);

public sealed record PluginDescription(
    string Id,
    string Name,
    string Author,
    string Description,
    Uri? Repository,
    IReadOnlyList<string> Platforms,
    int? Contracts)
{
    /// <summary>The version that is offered, as the assembly states it; null where that is not said.</summary>
    public string? Version { get; init; }

    /// <summary>What to fetch to install it; null for a plugin that is listed and linked only.</summary>
    public PluginDownload? Download { get; init; }

    /// <summary>
    /// What the author says the plugin can do, and what for. Null where the description says nothing
    /// of it, and then nothing is said about it; empty where the author says the plugin does none of it.
    /// </summary>
    public IReadOnlyList<DeclaredCapability>? Capabilities { get; init; }

    /// <summary>The system Meerkat runs on, as an entry names it among its <see cref="Platforms"/>.</summary>
    public static string CurrentPlatform => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    /// <summary>
    /// True if the entry offers a later version than the one that is installed. False where one of
    /// the two is not known: nothing is called an update that cannot be told to be one.
    /// </summary>
    public bool IsLaterThan(string? installed) =>
        Number(Version) is { } offered && Number(installed) is { } present && offered > present;

    // The numbers of a version, without what follows them: "1.4.0-preview.2" counts as 1.4.0.
    private static Version? Number(string? version) =>
        System.Version.TryParse(version?.Split('-', '+')[0], out var number) ? number : null;

    /// <summary>More than a description will ever hold, and little enough to read whatever lies there instead.</summary>
    public const int MaxCharacters = 100_000;

    /// <summary>The namespace of an entry of the registry, in its first form.</summary>
    public static readonly XNamespace Namespace = "https://dominique-boerner.github.io/meerkat/registry/1";

    /// <summary>The name of the file a plugin describes itself in: that of its entry in the registry.</summary>
    public static string FileName(string id) => id + ".xml";

    /// <summary>
    /// Reads the description a plugin brought along; null if it brought none, or one that is not in
    /// order or of another plugin. A plugin works without one, so nothing is said about it then.
    /// </summary>
    /// <param name="directory">The folder of the plugin, named like its Id.</param>
    public static PluginDescription? ReadFrom(string directory)
    {
        var id = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        var path = Path.Combine(directory, FileName(id));
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            // No document type, and nothing is fetched while it is read.
            using var reader = XmlReader.Create(path, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxCharacters,
            });
            return XDocument.Load(reader).Root is { } root
                && root.Name == Namespace + "Plugin"
                && Read(root) is { } description
                && string.Equals(description.Id, id, StringComparison.OrdinalIgnoreCase)
                    ? description
                    : null;
        }
        catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads an entry; null if it lacks its Id, its name, its author or what it does. Elements this
    /// version does not know are ignored, so an entry may gain some.
    /// </summary>
    public static PluginDescription? Read(XElement plugin)
    {
        var id = Text(plugin, "Id");
        var name = Text(plugin, "Name");
        var author = Text(plugin, "Author");
        var description = Text(plugin, "Description");
        if (id is null || name is null || author is null || description is null)
        {
            return null;
        }

        var platforms = plugin.Element(Namespace + "Platforms")?.Elements(Namespace + "Platform")
            .Select(platform => platform.Value.Trim())
            .Where(platform => platform.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList() ?? [];
        return new PluginDescription(
            id,
            name,
            author,
            description,
            Uri.TryCreate(Text(plugin, "Repository"), UriKind.Absolute, out var repository) && repository.Scheme == Uri.UriSchemeHttps ? repository : null,
            platforms,
            int.TryParse(Text(plugin, "Contracts"), NumberStyles.None, CultureInfo.InvariantCulture, out var contracts) ? contracts : null)
        {
            Version = Text(plugin, "Version"),
            Download = ReadDownload(plugin.Element(Namespace + "Download")),
            Capabilities = PluginDeclaration.Read(plugin),
        };
    }

    // Only what can be checked is of use: an address that is fetched over https, and the whole of a SHA-256.
    private static PluginDownload? ReadDownload(XElement? download)
    {
        if (download is null
            || !Uri.TryCreate(Text(download, "Url"), UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps
            || Text(download, "Sha256") is not { Length: 64 } hash || !hash.All(Uri.IsHexDigit))
        {
            return null;
        }

        return new PluginDownload(url, hash.ToLowerInvariant());
    }

    // One line, whatever the file holds: a name is shown as a name.
    private static string? Text(XElement plugin, string name) =>
        plugin.Element(Namespace + name)?.Value is { } value && string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is { Length: > 0 } line
            ? line
            : null;
}

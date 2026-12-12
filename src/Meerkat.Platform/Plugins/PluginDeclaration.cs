using System.Xml.Linq;

namespace Meerkat.Platform.Plugins;

/// <summary>Something the author of a plugin says it can do, and what for.</summary>
/// <param name="Id">The id of the ability, one of <see cref="PluginAbilities.All"/>.</param>
/// <param name="Text">The sentence of the author on what the plugin uses it for, on one line; empty where none was written.</param>
public sealed record DeclaredCapability(string Id, string Text);

/// <summary>
/// What the author of a plugin declares that it can do: the &lt;Capabilities&gt; of its description.
/// It is what the author says and is checked by nobody; Meerkat and the check of the registry hold it
/// against what they found in the code (<see cref="PluginFindings"/>), and both read it here.
/// </summary>
public static class PluginDeclaration
{
    /// <summary>
    /// Reads the declaration of a &lt;Plugin&gt;, in the order of <see cref="PluginAbilities.All"/>.
    /// Null if the description has no &lt;Capabilities&gt;: the author says nothing then. An empty list
    /// for an element without entries: the author says the plugin does none of it. An id this version
    /// does not know is left out, so that a later format can be read; of an id that is named twice the
    /// first counts.
    /// </summary>
    public static IReadOnlyList<DeclaredCapability>? Read(XElement plugin)
    {
        // The namespace is that of the element itself, whichever form of the registry it is of.
        var space = plugin.Name.Namespace;
        if (plugin.Element(space + "Capabilities") is not { } capabilities)
        {
            return null;
        }

        var declared = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var capability in capabilities.Elements(space + "Capability"))
        {
            if (capability.Attribute("Id")?.Value.Trim() is { } id && PluginAbilities.Find(id) is not null)
            {
                // One line, whatever the file holds, as with the rest of a description.
                declared.TryAdd(id, string.Join(' ', capability.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
            }
        }

        return [.. PluginAbilities.All.Where(ability => declared.ContainsKey(ability.Id)).Select(ability => new DeclaredCapability(ability.Id, declared[ability.Id]))];
    }
}

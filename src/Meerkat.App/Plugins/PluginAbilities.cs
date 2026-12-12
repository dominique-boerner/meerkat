using Meerkat.Platform.Plugins;

namespace Meerkat.App.Plugins;

/// <summary>Something a plugin can do, in the words the user reads.</summary>
/// <param name="Id">Identifies it, to tell what a new version can do that the one before could not.</param>
/// <param name="Text">What the plugin can do: "Start programs on this computer".</param>
/// <param name="Detail">What that means, where the text does not say it; else null.</param>
/// <param name="Chip">The same in two or three words that begin with what it does, for the row of the plugin: "Reads notes".</param>
/// <param name="IsSensitive">True for what reaches for sign-ins, machines, the system or what the user wrote; false for what nearly every plugin does.</param>
/// <param name="Kinds">The kinds of <see cref="PluginFindings"/> that tell it.</param>
public sealed record PluginAbility(string Id, string Text, string? Detail, string Chip, bool IsSensitive, IReadOnlyList<string> Kinds);

/// <summary>An ability that was found in a plugin, with what told it.</summary>
/// <param name="Evidence">The types and members that were found, and the libraries of the plugin that do the same.</param>
public sealed record FoundAbility(PluginAbility Ability, string Evidence);

/// <summary>What the kinds Meerkat finds in the code of a plugin mean to the user.</summary>
public static class PluginAbilities
{
    private const int MaxTypes = 4;
    private const int MaxMembers = 3;

    /// <summary>Every ability, the sensitive ones first, in the order they are shown.</summary>
    public static IReadOnlyList<PluginAbility> All { get; } =
    [
        new("accounts", "Read your accounts and their secrets", "Tokens, passwords and keys you entered under Accounts.", "Reads accounts", true, [PluginFindings.Accounts]),

        // The store is one for all of Meerkat: who is handed it reads under any key, also those of the accounts and the machines.
        new("secrets", "Read every secret Meerkat keeps", "Its own, and those of your accounts, your machines and other plugins: the store is not divided.", "Reads all secrets", true, [PluginFindings.Secrets]),
        new("ssh", "Connect to your machines over SSH", "Uses the machines you added and their sign-ins.", "Uses SSH", true, [PluginFindings.Machines, PluginFindings.Ssh]),
        new("programs", "Start programs on this computer", null, "Starts programs", true, [PluginFindings.Programs]),
        new("native-code", "Call native code", "Meerkat can't check what it does with that.", "Calls native code", true, [PluginFindings.NativeCode]),
        new("loads-code", "Load more code while it runs", "Meerkat can't check that code.", "Loads code", true, [PluginFindings.LoadsCode]),
        new("notes", "Read your notes", "The notes of the Notes widget, with their text.", "Reads notes", true, [PluginFindings.Notes]),
        new("writes-notes", "Write notes", null, "Writes notes", false, [PluginFindings.WritesNotes]),
        new("reports", "Read what your widgets report", null, "Reads reports", false, [PluginFindings.Reports]),
        new("registry", "Read and change the Windows registry", null, "Uses registry", false, [PluginFindings.Registry]),
        new("network", "Connect to the internet and your network", null, "Uses network", false, [PluginFindings.Network]),
        new("files", "Read and change files", null, "Uses files", false, [PluginFindings.Files]),
    ];

    /// <summary>The abilities that were found, in the order of <see cref="All"/>.</summary>
    public static IReadOnlyList<FoundAbility> Of(PluginFindings found) =>
    [
        .. All
            .Select(ability => (Ability: ability, Found: found.Found.Where(finding => ability.Kinds.Contains(finding.Kind.Id)).ToList()))
            .Where(ability => ability.Found.Count > 0)
            .Select(ability => new FoundAbility(ability.Ability, Evidence(ability.Found))),
    ];

    // A line for each type the plugin itself uses, with the members that say what for, and a line for what its libraries use.
    private static string Evidence(IReadOnlyList<PluginFinding> found)
    {
        var lines = new List<string>();
        // A type with the members that say what it is used for comes before one that is only named.
        var own = Merge(found.SelectMany(finding => finding.Types)).OrderBy(type => type.Members.Count == 0).ToList();
        var imports = found.Where(finding => finding.Kind.Id == PluginFindings.NativeCode).SelectMany(finding => finding.Calls).Distinct(StringComparer.Ordinal).ToList();
        lines.AddRange(own.Take(MaxTypes).Select(type => type.Members.Count == 0 ? type.Type : $"{type.Type} · {Some(type.Members, MaxMembers)}"));
        if (own.Count > MaxTypes)
        {
            lines.Add($"and {own.Count - MaxTypes} more types");
        }

        if (imports.Count > 0)
        {
            lines.Add(Some(imports, MaxTypes));
        }

        if (lines.Count > 0)
        {
            lines.Add("in the plugin's code");
        }

        var libraries = found.SelectMany(finding => finding.Libraries).Distinct(StringComparer.Ordinal).ToList();
        if (libraries.Count > 0)
        {
            var types = Merge(found.SelectMany(finding => finding.LibraryTypes)).Select(type => type.Type).ToList();
            var from = libraries.Count == 1 ? $"in {libraries[0]}, a library it ships" : $"in {string.Join(", ", libraries)}, libraries it ships";
            lines.Add(types.Count == 0 ? from : $"{Some(types, MaxTypes)} · {from}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    // The same type of two kinds once, by its short name, with members a reader knows: no accessor and no constructor.
    private static List<(string Type, List<string> Members)> Merge(IEnumerable<PluginFoundType> types) =>
    [
        .. types
            .GroupBy(type => type.Type[(type.Type.LastIndexOf('.') + 1)..], StringComparer.Ordinal)
            .Select(group => (group.Key, group.SelectMany(type => type.Members).OrderBy(IsAccessor).Select(Plain).OfType<string>().Distinct(StringComparer.Ordinal).ToList())),
    ];

    // What the plugin calls says more than what it reads, so methods come first.
    private static bool IsAccessor(string member) => Plain(member) != member;

    // "get_ExitCode" is the property ExitCode, "add_Changed" the event Changed; a constructor says nothing the type does not.
    private static string? Plain(string member)
    {
        if (member is ".ctor" or ".cctor")
        {
            return null;
        }

        foreach (var prefix in new[] { "get_", "set_", "add_", "remove_" })
        {
            if (member.StartsWith(prefix, StringComparison.Ordinal))
            {
                return member[prefix.Length..];
            }
        }

        return member;
    }

    private static string Some(IReadOnlyList<string> names, int max) =>
        string.Join(", ", names.Take(max)) + (names.Count > max ? $" and {names.Count - max} more" : null);
}

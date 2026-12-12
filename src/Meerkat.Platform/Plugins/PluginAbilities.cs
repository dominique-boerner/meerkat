namespace Meerkat.Platform.Plugins;

/// <summary>Something a plugin can do, in the words the user reads.</summary>
/// <param name="Id">
/// Identifies it, to tell what a new version can do that the one before could not, and names it where
/// the author of a plugin declares it (<see cref="PluginDeclaration"/>). It is part of the format of
/// the description of a plugin: it is never renamed, also when the text and the chip change.
/// </param>
/// <param name="Text">What the plugin can do: "Start programs on this computer".</param>
/// <param name="Detail">What that means, where the text does not say it; else null.</param>
/// <param name="Chip">The same in two or three words that begin with what it does, for the row of the plugin: "Reads notes".</param>
/// <param name="IsSensitive">True for what reaches for sign-ins, machines, the system or what the user wrote; false for what nearly every plugin does.</param>
/// <param name="Kinds">The kinds of <see cref="PluginFindings"/> that tell it.</param>
public sealed record PluginAbility(string Id, string Text, string? Detail, string Chip, bool IsSensitive, IReadOnlyList<string> Kinds);

/// <summary>An ability that was found in a plugin, with what told it.</summary>
/// <param name="Evidence">The types and members that were found, and the libraries of the plugin that do the same.</param>
public sealed record FoundAbility(PluginAbility Ability, string Evidence)
{
    /// <summary>The same in parts: a line for the code of the plugin and one for the libraries it ships.</summary>
    public IReadOnlyList<AbilitySource> Sources { get; init; } = [];

    /// <summary>Every type and member that was found, for who wants to see all of it.</summary>
    public string Full { get; init; } = string.Empty;
}

/// <summary>Where an ability was found, and the type that tells it.</summary>
/// <param name="Origin">"Plugin" for the code of the plugin itself, "Library" or "Libraries" for what it ships.</param>
/// <param name="Type">The type the ability rests on, such as Process; types a library uses, where there are few.</param>
/// <param name="Members">Up to three members of it that say what it is used for, led by " · "; empty where none is named.</param>
/// <param name="Rest">What is not named, as a number, and the files of the libraries.</param>
public sealed record AbilitySource(string Origin, string Type, string Members, string Rest)
{
    public string Line => (Type + Members + Rest).TrimStart(' ', '·');
}

/// <summary>What the kinds Meerkat finds in the code of a plugin mean to the user.</summary>
public static class PluginAbilities
{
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

    /// <summary>The ability of an id, as a declaration names it; null for an id this version does not know.</summary>
    public static PluginAbility? Find(string id) => All.FirstOrDefault(ability => string.Equals(ability.Id, id, StringComparison.Ordinal));

    /// <summary>The abilities that were found, in the order of <see cref="All"/>.</summary>
    public static IReadOnlyList<FoundAbility> Of(PluginFindings found) =>
    [
        .. All
            .Select(ability => (Ability: ability, Found: found.Found.Where(finding => ability.Kinds.Contains(finding.Kind.Id)).ToList()))
            .Where(ability => ability.Found.Count > 0)
            .Select(ability => Found(ability.Ability, ability.Found)),
    ];

    /// <summary>The ids of the abilities that were found in a version and not in the one before it.</summary>
    public static IReadOnlySet<string> NewIn(PluginFindings found, PluginFindings before)
    {
        var known = Of(before).Select(ability => ability.Ability.Id).ToHashSet(StringComparer.Ordinal);
        return Of(found).Select(ability => ability.Ability.Id).Where(id => !known.Contains(id)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// True if a version can do more than the one before it: something was found in it that was not
    /// found in that one, or its code could not be read, and then nothing is known of what it can do.
    /// This decides both whether an update is asked about and whether it is fetched without a click.
    /// </summary>
    public static bool CanDoMore(PluginFindings found, PluginFindings before) => !found.WasRead || NewIn(found, before).Count > 0;

    // The types an ability rests on, the first that is found being named: HttpClient says "network", HttpMethod only comes with it.
    private static readonly Dictionary<string, string[]> Entries = new(StringComparer.Ordinal)
    {
        ["accounts"] = ["IMeerkatAccounts"],
        ["secrets"] = ["IWidgetSecretStore"],
        ["ssh"] = ["ISshClient", "IMeerkatMachines", "IMachineActions"],
        ["programs"] = ["Process"],
        ["loads-code"] = ["AssemblyLoadContext", "Assembly"],
        ["notes"] = ["IMeerkatNotes"],
        ["writes-notes"] = ["IMeerkatNotes"],
        ["reports"] = ["IMeerkatReports"],
        ["registry"] = ["Registry", "RegistryKey"],
        ["network"] = ["HttpClient", "Socket", "TcpClient", "ClientWebSocket"],
        ["files"] = ["File", "Directory", "FileStream"],
    };

    private static FoundAbility Found(PluginAbility ability, IReadOnlyList<PluginFinding> found)
    {
        var sources = Sources(ability, found);
        return new FoundAbility(ability, string.Join(Environment.NewLine, sources.Select(source => source.Line)))
        {
            Sources = sources,
            Full = Full(ability, found),
        };
    }

    // A line for the code of the plugin and one for its libraries: the type the ability rests on, three of its members, the rest as a number.
    private static List<AbilitySource> Sources(PluginAbility ability, IReadOnlyList<PluginFinding> found)
    {
        var sources = new List<AbilitySource>();
        var own = InOrder(ability, Merge(found.SelectMany(finding => finding.Types)));
        var imports = found.Where(finding => finding.Kind.Id == PluginFindings.NativeCode).SelectMany(finding => finding.Calls).Distinct(StringComparer.Ordinal).ToList();
        if (own.Count > 0)
        {
            var (type, members) = own[0];
            var rest = (members.Count > MaxMembers ? $" and {members.Count - MaxMembers} more" : string.Empty)
                + (own.Count == 2 ? " · 1 more type" : own.Count > 2 ? $" · {own.Count - 1} more types" : string.Empty);
            sources.Add(new AbilitySource("Plugin", type, members.Count == 0 ? string.Empty : " · " + string.Join(", ", members.Take(MaxMembers)), rest));
        }
        else if (imports.Count > 0)
        {
            sources.Add(new AbilitySource("Plugin", string.Join(", ", imports.Take(MaxMembers)), string.Empty, imports.Count > MaxMembers ? $" and {imports.Count - MaxMembers} more" : string.Empty));
        }

        var libraries = found.SelectMany(finding => finding.Libraries).Distinct(StringComparer.Ordinal).ToList();
        if (libraries.Count > 0)
        {
            var types = InOrder(ability, Merge(found.SelectMany(finding => finding.LibraryTypes)));
            var from = " · in " + string.Join(", ", libraries);
            var origin = libraries.Count == 1 ? "Library" : "Libraries";
            sources.Add(types.Count switch
            {
                0 => new AbilitySource(origin, string.Empty, string.Empty, from),
                1 => new AbilitySource(origin, types[0].Type, types[0].Members.Count == 0 ? string.Empty : " · " + Some(types[0].Members, MaxMembers), from),
                <= MaxMembers => new AbilitySource(origin, string.Join(", ", types.Select(type => type.Type)), string.Empty, from),
                _ => new AbilitySource(origin, types[0].Type, string.Empty, $" and {types.Count - 1} more" + from),
            });
        }

        return sources;
    }

    // The type the ability rests on first; of the others, those whose members say something before those that are only named.
    private static List<(string Type, List<string> Members)> InOrder(PluginAbility ability, List<(string Type, List<string> Members)> types)
    {
        var entries = Entries.GetValueOrDefault(ability.Id, []);
        return
        [
            .. types
                .OrderBy(type => Array.IndexOf(entries, type.Type) is >= 0 and var index ? index : int.MaxValue)
                .ThenByDescending(type => type.Members.Count),
        ];
    }

    // All of it, as it stands in the metadata: for the clipboard, not for the page.
    private static string Full(PluginAbility ability, IReadOnlyList<PluginFinding> found)
    {
        var lines = new List<string> { ability.Text };
        lines.AddRange(found.SelectMany(finding => finding.Types).Select(type => $"  plugin: {type.Type}" + (type.Members.Count == 0 ? null : " · " + string.Join(", ", type.Members))));
        lines.AddRange(found.Where(finding => finding.Kind.Id == PluginFindings.NativeCode).SelectMany(finding => finding.Calls).Select(import => $"  plugin: {import}"));
        var libraries = found.SelectMany(finding => finding.Libraries).Distinct(StringComparer.Ordinal).ToList();
        if (libraries.Count > 0)
        {
            lines.Add($"  libraries: {string.Join(", ", libraries)}");
            lines.AddRange(found.SelectMany(finding => finding.LibraryTypes).Select(type => $"    {type.Type}" + (type.Members.Count == 0 ? null : " · " + string.Join(", ", type.Members))));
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

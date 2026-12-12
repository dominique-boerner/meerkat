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
    private const int MaxNamed = 6;

    /// <summary>Every ability, the sensitive ones first, in the order they are shown.</summary>
    public static IReadOnlyList<PluginAbility> All { get; } =
    [
        new("accounts", "Read your accounts and their secrets", "Tokens, passwords and keys you entered under Accounts.", "Reads accounts", true, [PluginFindings.Accounts, PluginFindings.Secrets]),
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

    // What the plugin itself refers to, shortened to type and member, and the libraries it brings that do the same.
    private static string Evidence(IReadOnlyList<PluginFinding> found)
    {
        var calls = found.SelectMany(finding => finding.Calls).Select(Short).Distinct(StringComparer.Ordinal).ToList();
        var libraries = found.SelectMany(finding => finding.Libraries).Distinct(StringComparer.Ordinal).ToList();
        var parts = new List<string>();
        if (calls.Count > 0)
        {
            parts.Add(string.Join(", ", calls.Take(MaxNamed)) + (calls.Count > MaxNamed ? $" and {calls.Count - MaxNamed} more" : null));
        }

        if (libraries.Count > 0)
        {
            parts.Add("in " + string.Join(", ", libraries));
        }

        return string.Join(" · ", parts);
    }

    // "System.Diagnostics.Process.Start" as "Process.Start"; a function of a native library stays as it is.
    private static string Short(string call)
    {
        if (call.Contains('!'))
        {
            return call;
        }

        var parts = call.Split('.');
        return parts.Length <= 2 ? call : parts[^2] + "." + parts[^1];
    }
}

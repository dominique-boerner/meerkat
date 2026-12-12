using System.IO.Compression;

namespace Meerkat.Platform.Plugins;

/// <summary>Something a plugin can reach for, told by what its code refers to.</summary>
/// <param name="Id">What the kind is called in code, such as "accounts".</param>
/// <param name="Title">What a report calls it: "Asks Meerkat for the accounts".</param>
/// <param name="Names">The types and members that tell it. A name stands for the type and all of its members.</param>
public sealed record PluginKind(string Id, string Title, IReadOnlyList<string> Names);

/// <summary>A kind that was found in a plugin.</summary>
/// <param name="Calls">What the plugin itself refers to of the kind; a member says more than its type, which is then left out.</param>
/// <param name="Libraries">The libraries the plugin brings that refer to something of the kind, by their file names.</param>
public sealed record PluginFinding(PluginKind Kind, IReadOnlyList<string> Calls, IReadOnlyList<string> Libraries)
{
    /// <summary>What the plugin itself refers to, a type each with the members of it that are used.</summary>
    public IReadOnlyList<PluginFoundType> Types { get; init; } = [];

    /// <summary>The types of the kind the libraries of the plugin refer to, so that what a library does can be checked too.</summary>
    public IReadOnlyList<PluginFoundType> LibraryTypes { get; init; } = [];
}

/// <summary>A type that was found in use, by its full name, and the members of it that are referred to.</summary>
public sealed record PluginFoundType(string Type, IReadOnlyList<string> Members);

/// <summary>
/// What the code of a plugin can reach for, read from the metadata of its assemblies. Nothing of the
/// plugin is loaded or run for it. It is what the code refers to and no more: what a plugin reaches
/// through reflection is not seen, and nothing here keeps a plugin from anything.
/// </summary>
/// <param name="Found">The kinds that were found, in the order of <see cref="Kinds"/>.</param>
/// <param name="Assemblies">The assemblies that were read, by their file names.</param>
/// <param name="WasRead">False if the assembly of the plugin itself could not be read; nothing is known of the plugin then.</param>
public sealed record PluginFindings(IReadOnlyList<PluginFinding> Found, IReadOnlyList<string> Assemblies, bool WasRead)
{
    public const string Accounts = "accounts";
    public const string Secrets = "secrets";
    public const string Machines = "machines";
    public const string Ssh = "ssh";
    public const string Programs = "programs";
    public const string NativeCode = "native-code";
    public const string LoadsCode = "loads-code";
    public const string Notes = "notes";
    public const string WritesNotes = "writes-notes";
    public const string NoteMenu = "note-menu";
    public const string Reports = "reports";
    public const string ReportActions = "report-actions";
    public const string Registry = "registry";
    public const string Network = "network";
    public const string Files = "files";

    /// <summary>The kinds that are looked for.</summary>
    public static IReadOnlyList<PluginKind> Kinds { get; } =
    [
        new(Programs, "Starts programs", ["System.Diagnostics.Process", "System.Diagnostics.ProcessStartInfo"]),
        new(Network, "Uses the network", ["System.Net"]),
        new(Files, "Reads or writes files", ["System.IO.File", "System.IO.Directory", "System.IO.FileInfo", "System.IO.DirectoryInfo", "System.IO.FileStream", "System.IO.FileSystemWatcher", "System.IO.DriveInfo"]),
        new(Registry, "Uses the registry of Windows", ["Microsoft.Win32.Registry", "Microsoft.Win32.RegistryKey"]),
        new(LoadsCode, "Loads code while it runs", ["System.Reflection.Assembly.Load", "System.Reflection.Assembly.LoadFrom", "System.Reflection.Assembly.LoadFile", "System.Runtime.Loader.AssemblyLoadContext", "System.Reflection.Emit", "System.Runtime.InteropServices.NativeLibrary"]),
        new(Accounts, "Asks Meerkat for the accounts", ["Meerkat.Abstractions.Accounts.IMeerkatAccounts", "Meerkat.Abstractions.IMeerkatApp.get_Accounts"]),
        new(Secrets, "Asks Meerkat for the secret store", ["Meerkat.Abstractions.IWidgetSecretStore"]),

        // What the user wrote and what the widgets know of their work: said apart from files, as it is theirs.
        new(Notes, "Reads the notes", ["Meerkat.Abstractions.Notes.IMeerkatNotes.ListNotes", "Meerkat.Abstractions.Notes.IMeerkatNotes.SearchNotes", "Meerkat.Abstractions.Notes.NoteContext.get_FilePath", "Meerkat.Abstractions.Notes.NoteSummary", "Meerkat.Abstractions.Notes.NoteMatch"]),
        new(WritesNotes, "Writes notes", ["Meerkat.Abstractions.Notes.IMeerkatNotes.AddQuickNote", "Meerkat.Abstractions.Notes.IMeerkatNotes.CreateNote"]),
        new(NoteMenu, "Adds to the menu of a note", ["Meerkat.Abstractions.Notes.IMeerkatNotes.get_NoteMenu"]),
        new(Reports, "Reads what the widgets report", ["Meerkat.Abstractions.IMeerkatReports.All", "Meerkat.Abstractions.IMeerkatReports.add_Changed", "Meerkat.Abstractions.WidgetReportSource"]),
        new(ReportActions, "Adds actions to what the widgets report", ["Meerkat.Abstractions.IMeerkatReports.get_Actions"]),
        new(Machines, "Asks Meerkat for the machines", ["Meerkat.Abstractions.IMeerkatMachines", "Meerkat.Abstractions.IMeerkatApp.get_Machines", "Meerkat.Abstractions.IMachineActions", "Meerkat.Abstractions.IWidgetMachineActions"]),
        new(Ssh, "Uses SSH", ["Meerkat.Ssh"]),

        // Told by the functions of native libraries an assembly declares, not by a name.
        new(NativeCode, "Calls native code", []),
    ];

    /// <summary>For a plugin of which nothing could be read.</summary>
    public static PluginFindings Unread { get; } = new([], [], WasRead: false);

    /// <summary>True if the kind was found, in the plugin itself or in a library it brings.</summary>
    public bool Has(string kind) => Found.Any(finding => finding.Kind.Id == kind);

    /// <summary>What was found in these assemblies.</summary>
    /// <param name="id">The id of the plugin, whose assembly is the plugin itself; the others are libraries it brings.</param>
    /// <param name="assemblies">The assemblies of the plugin, by their file names.</param>
    public static PluginFindings Of(string id, IReadOnlyDictionary<string, AssemblyFacts> assemblies)
    {
        var own = id + ".dll";
        var plugin = assemblies.TryGetValue(own, out var facts) ? facts : null;
        var found = new List<PluginFinding>();
        foreach (var kind in Kinds)
        {
            List<string> calls;
            List<string> libraries;
            if (kind.Id == NativeCode)
            {
                calls = plugin is null ? [] : [.. plugin.NativeImports.Order(StringComparer.Ordinal)];
                libraries = [.. assemblies.Where(assembly => assembly.Key != own && assembly.Value.NativeImports.Count > 0).Select(assembly => assembly.Key).Order(StringComparer.Ordinal)];
            }
            else
            {
                bool Matches(string call) => kind.Names.Any(name => call == name || call.StartsWith(name + ".", StringComparison.Ordinal));

                var matched = plugin is null ? [] : plugin.Calls.Where(Matches).ToList();
                calls = [.. matched.Where(call => !matched.Any(other => other.StartsWith(call + ".", StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
                libraries = [.. assemblies.Where(assembly => assembly.Key != own && assembly.Value.Calls.Any(Matches)).Select(assembly => assembly.Key).Order(StringComparer.Ordinal)];
            }

            if (calls.Count > 0 || libraries.Count > 0)
            {
                found.Add(new PluginFinding(kind, calls, libraries)
                {
                    Types = kind.Id == NativeCode || plugin is null ? [] : Group(plugin.Calls, plugin.Calls.Where(call => MatchesKind(kind, call))),
                    LibraryTypes = kind.Id == NativeCode
                        ? []
                        : Group(
                            assemblies.Where(assembly => assembly.Key != own).SelectMany(assembly => assembly.Value.Calls).ToHashSet(StringComparer.Ordinal),
                            assemblies.Where(assembly => assembly.Key != own).SelectMany(assembly => assembly.Value.Calls).Where(call => MatchesKind(kind, call))),
                });
            }
        }

        return new PluginFindings(found, [.. assemblies.Keys.Order(StringComparer.Ordinal)], WasRead: plugin is not null);
    }

    private static bool MatchesKind(PluginKind kind, string call) =>
        kind.Names.Any(name => call == name || call.StartsWith(name + ".", StringComparison.Ordinal));

    // "Namespace.Type.Member" is told from "Namespace.Type" by the type being referred to as well.
    private static IReadOnlyList<PluginFoundType> Group(IReadOnlySet<string> all, IEnumerable<string> matched)
    {
        var types = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var call in matched)
        {
            var (type, member) = Split(all, call);
            if (!types.TryGetValue(type, out var members))
            {
                types[type] = members = new SortedSet<string>(StringComparer.Ordinal);
            }

            if (member is not null)
            {
                members.Add(member);
            }
        }

        return [.. types.Select(type => new PluginFoundType(type.Key, [.. type.Value]))];
    }

    private static (string Type, string? Member) Split(IReadOnlySet<string> all, string call)
    {
        foreach (var constructor in new[] { "..ctor", "..cctor" })
        {
            if (call.EndsWith(constructor, StringComparison.Ordinal))
            {
                return (call[..^constructor.Length], constructor[1..]);
            }
        }

        var dot = call.LastIndexOf('.');
        var parent = dot > 0 ? call[..dot] : null;

        // An assembly that refers to a member refers to its type as well; a namespace is never referred to.
        return parent is not null && all.Contains(parent) ? (parent, call[(dot + 1)..]) : (call, null);
    }

    /// <summary>What was found in the assemblies of a zip, read in memory: nothing is unpacked to the disk.</summary>
    /// <param name="maxBytes">What the assemblies may unpack to; more is not read, and nothing is known of the plugin then.</param>
    public static PluginFindings ReadZip(byte[] zip, string id, long maxBytes)
    {
        try
        {
            var assemblies = new Dictionary<string, AssemblyFacts>(StringComparer.Ordinal);
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            long unpacked = 0;
            var buffer = new byte[81920];
            foreach (var entry in archive.Entries.Where(entry => entry.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                using var from = entry.Open();
                using var memory = new MemoryStream();
                int read;
                while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
                {
                    // Counted as it is unpacked: the size a zip states about a file is not what it unpacks to.
                    unpacked += read;
                    if (unpacked > maxBytes)
                    {
                        return Unread;
                    }

                    memory.Write(buffer, 0, read);
                }

                if (AssemblyInspection.Read(memory.ToArray()) is { } facts)
                {
                    assemblies[entry.FullName.Replace('\\', '/')] = facts;
                }
            }

            return Of(id, assemblies);
        }
        catch (InvalidDataException)
        {
            return Unread;
        }
    }

    /// <summary>What is found in the assemblies of a folder, such as that of a plugin that is installed.</summary>
    public static PluginFindings ReadFolder(string directory, string id)
    {
        try
        {
            var assemblies = new Dictionary<string, AssemblyFacts>(StringComparer.Ordinal);
            foreach (var file in Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories))
            {
                if (AssemblyInspection.Read(File.ReadAllBytes(file)) is { } facts)
                {
                    assemblies[Path.GetRelativePath(directory, file).Replace('\\', '/')] = facts;
                }
            }

            return Of(id, assemblies);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Unread;
        }
    }
}

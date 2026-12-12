using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Meerkat.Abstractions;
using Meerkat.Platform.Plugins;
using Meerkat.Registry;
using Meerkat.Ssh;

namespace Meerkat.PluginCheck;

/// <summary>One step of the check: what it found, and what is wrong.</summary>
/// <param name="Findings">What a reviewer should know, a line each.</param>
/// <param name="Problems">What makes the check fail, a line each.</param>
public sealed record CheckStep(string Title, IReadOnlyList<string> Findings, IReadOnlyList<string> Problems)
{
    /// <summary>A table of the step, as lines of Markdown that stand between the problems and the findings; empty for a step without one.</summary>
    public IReadOnlyList<string> Table { get; init; } = [];
}

/// <summary>What the check found about the download of one entry.</summary>
public sealed record PluginReport(string Id, string? Version, IReadOnlyList<CheckStep> Steps)
{
    public int Problems => Steps.Sum(step => step.Problems.Count);

    public bool Passed => Problems == 0;

    public string ToMarkdown()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"## {Id}{(Version is null ? string.Empty : " " + Version)}\n\n");
        text.Append(Passed
            ? "**Nothing stands against it.** What follows is what a review starts from; the check decides nothing.\n"
            : string.Create(CultureInfo.InvariantCulture, $"**{(Problems == 1 ? "1 problem" : $"{Problems} problems")}**, marked below.\n"));
        foreach (var step in Steps)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n### {step.Title}\n\n");
            foreach (var problem in step.Problems)
            {
                text.Append(CultureInfo.InvariantCulture, $"- **Problem:** {problem}\n");
            }

            if (step.Table.Count > 0)
            {
                // A table is none unless a blank line stands before it, and what follows is no part of it after one.
                text.Append(step.Problems.Count > 0 ? "\n" : string.Empty);
                foreach (var row in step.Table)
                {
                    text.Append(CultureInfo.InvariantCulture, $"{row}\n");
                }

                text.Append(step.Findings.Count > 0 ? "\n" : string.Empty);
            }

            foreach (var finding in step.Findings)
            {
                text.Append(CultureInfo.InvariantCulture, $"- {finding}\n");
            }

            if (step.Problems.Count == 0 && step.Findings.Count == 0)
            {
                text.Append("- Nothing to say.\n");
            }
        }

        return text.ToString();
    }
}

/// <summary>
/// Looks at the download an entry of the registry names: that it is what the entry says, what is in it,
/// what it can do, and where it is from. It reads the assemblies and runs nothing of them. The entry and
/// the download come from whoever wrote the plugin, so nothing in them is taken on trust.
/// </summary>
public sealed partial class PluginChecker(IPluginSources sources, IReadOnlyDictionary<string, Version>? offered = null)
{
    // The limits Meerkat itself has when it installs a plugin.
    public const int MaxDownloadBytes = 100 * 1024 * 1024;
    public const long MaxUnpackedBytes = 400L * 1024 * 1024;
    public const int MaxFiles = 5000;

    private const int MaxListed = 20;

    // Where an author reads how to declare what a plugin can do.
    private const string DeclarationHelp = "https://dominique-boerner.github.io/meerkat/docs/plugins/publishing/#saying-what-your-plugin-can-do";

    // The words Meerkat marks a line with, where the declaration and the code differ.
    private const string NotDeclared = "not declared by the author";
    private const string NotSeen = "declared, not seen in the code";

    private static readonly XNamespace Ns = PluginRegistry.Namespace;

    /// <summary>The contracts with the version this repository has of each.</summary>
    public static IReadOnlyDictionary<string, Version> OfferedHere { get; } = new[] { typeof(IOverlayWidget).Assembly, typeof(ISshClient).Assembly }
        .Select(assembly => assembly.GetName())
        .ToDictionary(name => name.Name!, name => name.Version ?? new Version(0, 0), StringComparer.OrdinalIgnoreCase);

    private readonly IReadOnlyDictionary<string, Version> _offered = offered ?? OfferedHere;

    /// <summary>The files of a zip, by their names as the zip has them; fails for one that is more than a plugin is.</summary>
    public static IReadOnlyDictionary<string, byte[]> ReadZip(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        if (archive.Entries.Count > MaxFiles)
        {
            throw new InvalidDataException($"It holds more than {MaxFiles} files, which is more than Meerkat unpacks.");
        }

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long unpacked = 0;
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/'))
            {
                continue;
            }

            if (name.StartsWith('/') || name.Split('/').Contains("..") || name.Contains(':'))
            {
                throw new InvalidDataException($"It names a file outside the folder of the plugin: {name}");
            }

            using var from = entry.Open();
            using var memory = new MemoryStream();
            int read;
            while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
            {
                // Counted as it is unpacked: the size a zip states about a file is not what it unpacks to.
                unpacked += read;
                if (unpacked > MaxUnpackedBytes)
                {
                    throw new InvalidDataException($"It unpacks to more than {MaxUnpackedBytes / (1024 * 1024)} MB, which is more than Meerkat unpacks.");
                }

                memory.Write(buffer, 0, read);
            }

            files[name] = memory.ToArray();
        }

        return files;
    }

    /// <summary>The download of the entry, if it is what the entry says it is; fails otherwise.</summary>
    public async Task<byte[]> FetchAsync(RegistryEntry entry, CancellationToken cancellationToken)
    {
        var download = entry.Element.Element(Ns + "Download") ?? throw new InvalidDataException("The entry names no download.");
        var zip = await sources.DownloadAsync(new Uri(download.Element(Ns + "Url")!.Value), MaxDownloadBytes, cancellationToken).ConfigureAwait(false);
        var expected = download.Element(Ns + "Sha256")!.Value.Trim();
        var actual = Convert.ToHexStringLower(SHA256.HashData(zip));
        return string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase)
            ? zip
            : throw new InvalidDataException($"The entry names the SHA-256 `{expected}`, the file has `{actual}`.");
    }

    public async Task<PluginReport> CheckAsync(RegistryEntry entry, CancellationToken cancellationToken)
    {
        var version = entry.Element.Element(Ns + "Version")?.Value;
        var download = entry.Element.Element(Ns + "Download");
        if (download is null)
        {
            return new PluginReport(entry.Id, version, [new CheckStep("Download", ["The entry names no download, so there is nothing to look at. Meerkat lists the plugin with a link to its repository."], [])]);
        }

        var url = download.Element(Ns + "Url")!.Value;
        byte[] zip;
        try
        {
            zip = await FetchAsync(entry, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or TaskCanceledException or UriFormatException)
        {
            return new PluginReport(entry.Id, version, [new CheckStep("Download", [$"`{url}`"], [$"The download cannot be taken: {exception.Message}"])]);
        }

        var steps = new List<CheckStep>
        {
            new("Download", [$"`{url}`", $"{Size(zip.Length)}, and it has the SHA-256 the entry names."], []),
        };

        IReadOnlyDictionary<string, byte[]> files;
        try
        {
            files = ReadZip(zip);
        }
        catch (InvalidDataException exception)
        {
            steps.Add(new CheckStep("Content", [], [$"The file is no zip Meerkat unpacks: {exception.Message}"]));
            return new PluginReport(entry.Id, version, steps);
        }

        var assemblies = files
            .Where(file => file.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(file => (file.Key, Facts: AssemblyInspection.Read(file.Value)))
            .Where(file => file.Facts is not null)
            .ToDictionary(file => file.Key, file => file.Facts!, StringComparer.Ordinal);

        steps.Add(CheckContent(entry, files, assemblies));
        steps.Add(DescribeCapabilities(entry.Id, assemblies, PluginDeclaration.Read(entry.Element)));
        steps.Add(await CheckOriginAsync(entry, url, cancellationToken).ConfigureAwait(false));
        return new PluginReport(entry.Id, version, steps);
    }

    private CheckStep CheckContent(RegistryEntry entry, IReadOnlyDictionary<string, byte[]> files, Dictionary<string, AssemblyFacts> assemblies)
    {
        var findings = new List<string> { $"{files.Count} {(files.Count == 1 ? "file" : "files")}, {Size(files.Values.Sum(file => (long)file.Length))} unpacked." };
        var problems = new List<string>();
        var id = entry.Id;

        if (!files.TryGetValue(id + ".xml", out var descriptionFile))
        {
            problems.Add($"The zip has no `{id}.xml` at its top. Meerkat unpacks the zip into the folder of the plugin and looks for the file there.");
        }
        else
        {
            CompareDescription(entry, descriptionFile, problems);
        }

        if (!assemblies.TryGetValue(id + ".dll", out var plugin))
        {
            problems.Add(files.ContainsKey(id + ".dll")
                ? $"`{id}.dll` is no assembly of .NET."
                : $"The zip has no `{id}.dll` at its top. Meerkat unpacks the zip into the folder of the plugin and loads the assembly of that name.");
        }
        else
        {
            findings.Add($"`{id}.dll` states the version {plugin.Version}.");

            // The version of the entry is the one that is offered, as the assembly states it.
            var listed = entry.Element.Element(Ns + "Version")?.Value.Trim();
            if (listed is not null && listed.Split('-', '+')[0] != plugin.Version.ToString(3))
            {
                problems.Add($"`{id}.dll` states the version {plugin.Version.ToString(3)}, the entry says `Version` is `{listed}`.");
            }
            CheckContracts(entry, plugin, findings, problems);
        }

        foreach (var packed in files.Keys.Where(name => _offered.Keys.Any(contract => string.Equals(Path.GetFileName(name), contract + ".dll", StringComparison.OrdinalIgnoreCase))))
        {
            problems.Add($"`{packed}` is in the zip. Meerkat brings the contracts itself; reference the package with `ExcludeAssets=\"runtime\"`.");
        }

        var platforms = string.Join(", ", entry.Element.Element(Ns + "Platforms")?.Elements(Ns + "Platform").Select(platform => platform.Value) ?? []);
        var native = files.Keys.Where(name => !assemblies.ContainsKey(name) && IsLibrary(name)).Order(StringComparer.Ordinal).ToList();
        if (native.Count == 0)
        {
            findings.Add($"No native libraries. The entry names the platforms: {platforms}.");
        }
        else
        {
            findings.Add($"Native libraries, for the entry's platforms {platforms}:");
            findings.AddRange(native.Take(MaxListed).Select(name => $"&nbsp;&nbsp;`{name}` ({SystemOf(name)})"));
            if (native.Count > MaxListed)
            {
                findings.Add($"&nbsp;&nbsp;and {native.Count - MaxListed} more.");
            }
        }

        return new CheckStep("Content", findings, problems);
    }

    private static void CompareDescription(RegistryEntry entry, byte[] file, List<string> problems)
    {
        XElement root;
        try
        {
            // Written by a stranger: no document type, and nothing is fetched from anywhere.
            using var reader = XmlReader.Create(new MemoryStream(file), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            root = XDocument.Load(reader).Root!;
        }
        catch (XmlException exception)
        {
            problems.Add($"`{entry.Id}.xml` in the zip is not XML that can be read: {exception.Message}");
            return;
        }

        foreach (var name in new[] { "Id", "Version", "Contracts" })
        {
            var listed = entry.Element.Element(Ns + name)?.Value.Trim();
            var packed = root.Element(Ns + name)?.Value.Trim();

            // The file a plugin brings need not name a version: the assembly does, and is compared with the entry.
            if (name == "Version" && packed is null)
            {
                continue;
            }

            if (!string.Equals(listed, packed, StringComparison.Ordinal))
            {
                problems.Add($"`{entry.Id}.xml` in the zip says `{name}` is {Quoted(packed)}, the entry says {Quoted(listed)}.");
            }
        }

        // The file a plugin brings need not declare what it can do; one that does says what the entry says, as Meerkat reads the one before and the other after the installation.
        if (PluginDeclaration.Read(root) is { } inZip)
        {
            var inEntry = PluginDeclaration.Read(entry.Element) ?? [];
            var differing = PluginAbilities.All
                .Select(ability => ability.Id)
                .Where(id => inZip.FirstOrDefault(capability => capability.Id == id) != inEntry.FirstOrDefault(capability => capability.Id == id))
                .ToList();
            if (differing.Count > 0)
            {
                problems.Add($"`{entry.Id}.xml` in the zip declares other `<Capabilities>` than the entry: they differ in {Listed(differing)}. Both have to name the same abilities with the same sentences.");
            }
        }
    }

    private void CheckContracts(RegistryEntry entry, AssemblyFacts plugin, List<string> findings, List<string> problems)
    {
        var widgetContract = typeof(IOverlayWidget).Assembly.GetName().Name!;
        if (!plugin.References.ContainsKey(widgetContract))
        {
            problems.Add($"`{plugin.Name}.dll` is not built against {widgetContract}, so it is no plugin for Meerkat.");
            return;
        }

        _ = int.TryParse(entry.Element.Element(Ns + "Contracts")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var named);
        foreach (var (contract, host) in _offered.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!plugin.References.TryGetValue(contract, out var built))
            {
                continue;
            }

            findings.Add($"Built against {contract} {built.Major}.{built.Minor}; `main` has {host.Major}.{host.Minor}.");
            if (built.Major != named)
            {
                problems.Add($"It is built against {contract} {built.Major}.{built.Minor}, the entry says `Contracts` is {named}.");
            }
            else if (built.Major != host.Major)
            {
                problems.Add($"It is built against {contract} {built.Major}.{built.Minor}, Meerkat has {host.Major}.{host.Minor}. The plugin has to be rebuilt.");
            }
            else if (built.Minor > host.Minor)
            {
                problems.Add($"It needs {contract} {built.Major}.{built.Minor}, Meerkat has {host.Major}.{host.Minor}: no Meerkat can load it yet.");
            }
        }
    }

    /// <summary>
    /// What the plugin can reach for, read from what its assemblies refer to, held against what its
    /// author declares. What was found is listed and not judged, and so is the declaration: an author
    /// may leave it out, in whole or in part, and the report then says so for the review to read.
    /// </summary>
    /// <param name="id">The id of the plugin, whose assembly is the plugin itself; the others are libraries it brings.</param>
    /// <param name="assemblies">The assemblies of the download, by their file names.</param>
    /// <param name="declared">What the entry declares; null for an entry without &lt;Capabilities&gt;, which declares nothing.</param>
    public static CheckStep DescribeCapabilities(string id, IReadOnlyDictionary<string, AssemblyFacts> assemblies, IReadOnlyList<DeclaredCapability>? declared)
    {
        // What the plugin itself calls is named; of the libraries it brings, only that they do.
        var own = id + ".dll";
        var all = PluginFindings.Of(id, assemblies);
        var findings = new List<string>();
        foreach (var found in all.Found.Where(found => found.Kind.Id != PluginFindings.NativeCode))
        {
            findings.Add($"**{found.Kind.Title}:** {Join(found.Calls.Count > 0 ? Listed(found.Calls) : null, found.Libraries.Count > 0 ? $"a library it brings does: {Listed(found.Libraries)}" : null)}");
        }

        var imports = assemblies.SelectMany(assembly => assembly.Value.NativeImports.Select(import => assembly.Key == own ? import : $"{import} (in {assembly.Key})")).Order(StringComparer.Ordinal).ToList();
        if (imports.Count > 0)
        {
            findings.Add($"**Calls native code:** {Listed(imports)}");
        }

        if (findings.Count == 0)
        {
            findings.Add("Nothing of what is looked for: no programs, network, files, registry, native code, loading of code, accounts, secrets, notes, reports, machines or SSH.");
        }

        // The declaration beside the code: an ability a line, by the list Meerkat itself reads a declaration by.
        var seen = PluginAbilities.Of(all).Select(ability => ability.Ability.Id).ToHashSet(StringComparer.Ordinal);
        var sentences = (declared ?? []).ToDictionary(capability => capability.Id, capability => capability.Text, StringComparer.Ordinal);
        var table = new List<string>();
        var problems = new List<string>();
        var notes = new List<string>();
        foreach (var ability in PluginAbilities.All)
        {
            var isFound = seen.Contains(ability.Id);
            var isDeclared = sentences.TryGetValue(ability.Id, out var sentence);
            if (!isFound && !isDeclared)
            {
                continue;
            }

            table.Add($"| {ability.Text} (`{ability.Id}`) | {(ability.IsSensitive ? "needs trust" : "common")} | {(isFound ? "yes" : "**no**")} | {(isDeclared ? "yes" : "**no**")} | {(isDeclared ? Verbatim(sentence!) : string.Empty)} |");
            if (declared is null)
            {
                // Nothing is declared, which the one line below says; Meerkat marks nothing then either.
                continue;
            }

            if (isFound && !isDeclared && ability.IsSensitive)
            {
                notes.Add($"Not declared: **{Lower(ability.Text)}** (`{ability.Id}`). It needs trust, and the author does not say what the plugin uses it for; Meerkat marks it “{NotDeclared}”.");
            }
            else if (isFound && !isDeclared)
            {
                notes.Add($"Not declared: **{Lower(ability.Text)}** (`{ability.Id}`). It is common, so nothing stands against it; Meerkat marks it “{NotDeclared}”.");
            }
            else if (!isFound)
            {
                notes.Add($"Declared and not seen in the code: **{Lower(ability.Text)}** (`{ability.Id}`). A plugin may reach for it in a way that is not seen here; Meerkat lists it as “{NotSeen}”.");
            }
        }

        if (table.Count > 0)
        {
            table.InsertRange(0, ["| It can | Group | Found in the code | Declared | What the author says |", "| --- | --- | --- | --- | --- |"]);
        }

        if (declared is null && seen.Count > 0)
        {
            notes.Add($"The entry has no `<Capabilities>`, so nothing is declared. That is up to the author: Meerkat shows the plugin with what it found. See [Saying what your plugin can do]({DeclarationHelp}).");
        }

        findings.AddRange(notes);
        findings.Add($"Read from the metadata of {assemblies.Count} {(assemblies.Count == 1 ? "assembly" : "assemblies")}: {Listed([.. assemblies.Keys.Order(StringComparer.Ordinal)])}. What a plugin reaches through reflection is not seen this way.");
        return new CheckStep("What it can do", findings, problems) { Table = table };
    }

    // "Start programs on this computer" within a sentence.
    private static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    /// <summary>
    /// The sentence of an author as a cell of a table in a comment on GitHub: every word as it was
    /// written, and nothing of it read as Markdown or HTML. It is text of a stranger, so it may neither
    /// break the table, nor draw a link or a picture, nor mention somebody or refer to an issue.
    /// </summary>
    public static string Verbatim(string text)
    {
        var cell = new StringBuilder();
        foreach (var character in text)
        {
            _ = character switch
            {
                '&' => cell.Append("&amp;"),
                '<' => cell.Append("&lt;"),
                '>' => cell.Append("&gt;"),
                '\\' or '`' or '*' or '_' or '[' or ']' or '(' or ')' or '|' or '~' or '!' or '$' => cell.Append('\\').Append(character),

                // No backslash keeps GitHub from a mention or a reference: a space of no width after the sign does.
                '@' or '#' => cell.Append(character).Append("&#8203;"),
                '\r' or '\n' or '\t' => cell.Append(' '),
                _ => cell.Append(character),
            };
        }

        // An address is shown and not linked, and "GH-1" refers to no issue.
        var shown = cell.ToString().Replace("://", ":&#8203;//", StringComparison.Ordinal).Replace("www.", "www&#8203;.", StringComparison.OrdinalIgnoreCase);
        return IssueReference().Replace(shown, "$0&#8203;");
    }

    // The other way GitHub knows to name an issue, besides the "#" that is handled sign by sign.
    [GeneratedRegex(@"(?i)\bGH-(?=\d)")]
    private static partial Regex IssueReference();

    private static string Join(string? first, string? second) => first is null ? second! : second is null ? first : $"{first}; {second}";

    private async Task<CheckStep> CheckOriginAsync(RegistryEntry entry, string url, CancellationToken cancellationToken)
    {
        var repository = entry.Element.Element(Ns + "Repository")?.Value ?? string.Empty;
        if (!Uri.TryCreate(repository, UriKind.Absolute, out var home) || !string.Equals(home.Host, "github.com", StringComparison.OrdinalIgnoreCase) || home.Segments.Length < 3)
        {
            return new CheckStep("Where it is from", [], [$"The repository `{repository}` is not one on github.com, so it cannot be told whether the download is a release of it."]);
        }

        var owner = home.Segments[1].TrimEnd('/');
        var name = home.Segments[2].TrimEnd('/');
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        var address = new Uri(url);
        var parts = address.AbsolutePath.Trim('/').Split('/');
        var isRelease = string.Equals(address.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            && address.Scheme == Uri.UriSchemeHttps
            && parts.Length == 6
            && string.Equals(parts[0], owner, StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[1], name, StringComparison.OrdinalIgnoreCase)
            && parts[2] == "releases"
            && parts[3] == "download";
        if (!isRelease)
        {
            return new CheckStep("Where it is from", [], [$"The download is no file of a release of `{owner}/{name}`, the repository the entry names. Such a file is at `https://github.com/{owner}/{name}/releases/download/<tag>/<file>`."]);
        }

        var tag = Uri.UnescapeDataString(parts[4]);
        try
        {
            return await sources.TagExistsAsync(owner, name, tag, cancellationToken).ConfigureAwait(false)
                ? new CheckStep("Where it is from", [$"A file of the release `{tag}` of [{owner}/{name}](https://github.com/{owner}/{name}/releases/tag/{Uri.EscapeDataString(tag)}), and the tag is there."], [])
                : new CheckStep("Where it is from", [], [$"`{owner}/{name}` has no tag `{tag}`. A release without its tag is a draft, or the tag was removed."]);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return new CheckStep("Where it is from", [], [$"GitHub could not be asked for the tag `{tag}` of `{owner}/{name}`: {exception.Message}"]);
        }
    }

    private static bool IsLibrary(string name) =>
        name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".so", StringComparison.OrdinalIgnoreCase)
        || name.Contains(".so.", StringComparison.OrdinalIgnoreCase);

    // By the folder .NET keeps native libraries in, "runtimes/<system>-<processor>/native"; else by the ending.
    private static string SystemOf(string name)
    {
        var parts = name.Split('/');
        var runtime = parts.Length > 2 && parts[0] == "runtimes" ? parts[1] : string.Empty;
        var system = runtime.StartsWith("win", StringComparison.Ordinal) ? "windows"
            : runtime.StartsWith("linux", StringComparison.Ordinal) ? "linux"
            : runtime.StartsWith("osx", StringComparison.Ordinal) ? "macos"
            : name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? "windows"
            : name.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase) ? "macos"
            : "linux";
        return runtime.Length > 0 ? $"{system}, {runtime}" : system;
    }

    private static string Listed(IReadOnlyList<string> names) =>
        string.Join(", ", names.Take(MaxListed).Select(name => $"`{name}`")) + (names.Count > MaxListed ? $", and {names.Count - MaxListed} more" : string.Empty);

    private static string Quoted(string? value) => value is null ? "nothing" : $"`{value}`";

    private static string Size(long bytes) => bytes < 1024 * 1024
        ? string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, bytes / 1024)} KB")
        : string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.0} MB");
}

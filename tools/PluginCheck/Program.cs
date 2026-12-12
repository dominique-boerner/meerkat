using Meerkat.PluginCheck;
using Meerkat.Registry;

// check <registry> <report> <Id> [<Id> ...]   looks at the download of each entry and writes what it found
//                                             as Markdown; fails if anything stands against one of them
// fetch <registry> <Id> <target>              takes the download of the entry, checks its SHA-256 and unpacks
//                                             it into <target>/<Id>, as Meerkat does when it installs it
//
// GITHUB_TOKEN, where it is set, is sent to the API of GitHub, which answers few questions without one.
if (args.Length < 4 || args[0] is not ("check" or "fetch") || (args[0] == "fetch" && args.Length != 4))
{
    Console.Error.WriteLine("Usage: check <registry folder> <report file> <Id> [<Id> ...] | fetch <registry folder> <Id> <target folder>");
    return 2;
}

var content = PluginRegistry.Read(args[1]);
foreach (var problem in content.Problems)
{
    Console.Error.WriteLine($"{args[1]}/{problem}");
}

RegistryEntry? Find(string id)
{
    var entry = content.Entries.FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));
    if (entry is null)
    {
        Console.Error.WriteLine($"{args[1]}: there is no entry \"{id}\" that is in order.");
    }

    return entry;
}

using var sources = new WebPluginSources(Environment.GetEnvironmentVariable("GITHUB_TOKEN"));
var checker = new PluginChecker(sources);
if (args[0] == "fetch")
{
    if (Find(args[2]) is not { } entry)
    {
        return 1;
    }

    try
    {
        var files = PluginChecker.ReadZip(await checker.FetchAsync(entry, CancellationToken.None));
        var target = Path.GetFullPath(Path.Combine(args[3], entry.Id));
        foreach (var (name, bytes) in files)
        {
            var path = Path.GetFullPath(Path.Combine(target, name));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        Console.WriteLine($"Unpacked {files.Count} files to {target}.");
        return 0;
    }
    catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or TaskCanceledException)
    {
        Console.Error.WriteLine($"{entry.Id}: {exception.Message}");
        return 1;
    }
}

var failed = false;
var report = new List<string>();
foreach (var id in args.Skip(3))
{
    if (Find(id) is not { } entry)
    {
        report.Add($"## {id}\n\n**Problem:** there is no entry of this Id that is in order; see the check of the registry.\n");
        failed = true;
        continue;
    }

    var found = await checker.CheckAsync(entry, CancellationToken.None);
    report.Add(found.ToMarkdown());
    failed |= !found.Passed;
    Console.WriteLine(found.Passed ? $"{id}: nothing stands against it." : $"{id}: {found.Problems} problem(s).");
}

File.WriteAllText(args[2], string.Join("\n", report));
Console.WriteLine($"Wrote the report to {args[2]}.");
return failed ? 1 : 0;

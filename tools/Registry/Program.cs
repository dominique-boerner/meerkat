using Meerkat.Registry;

// check <registry>            says what is wrong with the entries, and fails if anything is
// build <registry> <target>   checks them, then writes the list and its schema into the target folder
if (args.Length < 2 || args[0] is not ("check" or "build") || (args[0] == "build" && args.Length < 3))
{
    Console.Error.WriteLine("Usage: check <registry folder> | build <registry folder> <target folder>");
    return 2;
}

var directory = args[1];
var content = PluginRegistry.Read(directory);
foreach (var problem in content.Problems)
{
    Console.Error.WriteLine($"{directory}/{problem}");
}

if (content.Problems.Count > 0)
{
    var written = args[0] == "build" ? " Nothing was written." : string.Empty;
    Console.Error.WriteLine((content.Problems.Count == 1 ? "1 problem." : $"{content.Problems.Count} problems.") + written);
    return 1;
}

Console.WriteLine(content.Entries.Count == 1 ? "1 plugin, in order." : $"{content.Entries.Count} plugins, in order.");
if (args[0] == "build")
{
    PluginRegistry.Publish(directory, content.Entries, args[2]);
    Console.WriteLine($"Wrote {PluginRegistry.ListFile} and {PluginRegistry.SchemaFile} to {args[2]}.");
}

return 0;

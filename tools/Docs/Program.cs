using Meerkat.Docs;

// check <docs>            says what is wrong with the documentation, and fails if anything is
// build <docs> <target>   checks it, then writes the pages of the website into the target folder
if (args.Length < 2 || args[0] is not ("check" or "build") || (args[0] == "build" && args.Length < 3))
{
    Console.Error.WriteLine("Usage: check <docs folder> | build <docs folder> <target folder>");
    return 2;
}

var directory = args[1];
var content = DocsSite.Read(directory);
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

Console.WriteLine(content.Pages.Count == 1 ? "1 page, in order." : $"{content.Pages.Count} pages, in order.");
if (args[0] == "build")
{
    DocsSite.Publish(directory, content, args[2]);
    Console.WriteLine($"Wrote the pages to {args[2]}.");
}

return 0;

using System.Net;
using System.Reflection;
using System.Text;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Meerkat.Docs;

/// <summary>A heading of a page that can be linked to.</summary>
/// <param name="Level">2 for a part of the page, 3 for a part of that, and so on.</param>
/// <param name="Id">What a link names behind the #.</param>
/// <param name="Title">The heading as it is read.</param>
public sealed record DocsHeading(int Level, string Id, string Title);

/// <summary>One page of the documentation, read from one Markdown file.</summary>
/// <param name="Source">The file, from the folder of the documentation, with forward slashes.</param>
/// <param name="Url">Where the page is on the website, from the folder of the documentation; empty for its first page.</param>
/// <param name="Title">Its first heading.</param>
/// <param name="Label">What the list of pages calls it.</param>
/// <param name="Section">The part of the documentation it is listed under; empty for the first page.</param>
/// <param name="Lead">The paragraph right below the title, as HTML; empty if the page begins otherwise.</param>
/// <param name="Body">Everything below that, as HTML.</param>
/// <param name="Headings">The headings below the title.</param>
public sealed record DocsPage(
    string Source,
    string Url,
    string Title,
    string Label,
    string Section,
    string Lead,
    string Body,
    IReadOnlyList<DocsHeading> Headings);

/// <summary>What a folder of documentation holds, and what is wrong with it.</summary>
/// <param name="Pages">The pages, in the order the first page lists them, which itself comes first.</param>
/// <param name="Assets">Files the pages show, such as pictures, from the folder of the documentation.</param>
/// <param name="Problems">What is wrong, a line each, beginning with the file.</param>
public sealed record DocsContent(IReadOnlyList<DocsPage> Pages, IReadOnlyList<string> Assets, IReadOnlyList<string> Problems);

/// <summary>
/// The documentation: a folder of Markdown files that GitHub shows as they are, and the pages of the
/// website that are built from them. The first page, README.md, lists all others under headings, and
/// that list is the order and the navigation of the website. A link that leads nowhere is a problem,
/// so the documentation cannot be published with one.
/// </summary>
public static class DocsSite
{
    public const string IndexFile = "README.md";

    private const string Repository = "https://github.com/dominique-boerner/meerkat";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UsePipeTables()
        .UseAlertBlocks()
        .UseEmphasisExtras()
        .UseAutoLinks()
        .Build();

    /// <summary>Reads every Markdown file below <paramref name="directory"/> and checks its links.</summary>
    public static DocsContent Read(string directory)
    {
        var problems = new List<string>();
        var root = Path.GetFullPath(directory);
        if (!File.Exists(Path.Combine(root, IndexFile)))
        {
            return new DocsContent([], [], [$"{IndexFile}: the first page of the documentation is missing."]);
        }

        var sources = Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        var documents = new Dictionary<string, MarkdownDocument>(StringComparer.Ordinal);
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var headings = new Dictionary<string, IReadOnlyList<DocsHeading>>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            var document = Markdown.Parse(File.ReadAllText(Path.Combine(root, source)), Pipeline);
            documents[source] = document;
            headings[source] = [.. document.Descendants<HeadingBlock>().Skip(1).Select(heading => new DocsHeading(heading.Level, heading.GetAttributes().Id ?? string.Empty, TextOf(heading.Inline)))];

            if (document.FirstOrDefault() is HeadingBlock { Level: 1 } title)
            {
                titles[source] = TextOf(title.Inline);
            }
            else
            {
                problems.Add($"{source}: a page begins with its title, a heading of the first level.");
                titles[source] = source;
            }
        }

        // The first page says in which order the others come, and under which heading.
        var listed = new List<(string Source, string Label, string Section)>();
        var section = string.Empty;
        foreach (var block in documents[IndexFile])
        {
            if (block is HeadingBlock { Level: 2 } heading)
            {
                section = TextOf(heading.Inline);
            }
            else if (block is ListBlock list)
            {
                foreach (var link in list.OfType<ListItemBlock>().Select(item => item.Descendants<LinkInline>().FirstOrDefault()).OfType<LinkInline>())
                {
                    var target = Resolve(IndexFile, WithoutFragment(link.Url));
                    if (target is not null && documents.ContainsKey(target) && listed.All(entry => entry.Source != target))
                    {
                        listed.Add((target, TextOf(link), section));
                    }
                }
            }
        }

        foreach (var source in sources.Where(source => source != IndexFile && listed.All(entry => entry.Source != source)))
        {
            problems.Add($"{source}: {IndexFile} does not list this page, so nobody finds it.");
        }

        var order = new List<(string Source, string Label, string Section)> { (IndexFile, titles[IndexFile], string.Empty) };
        order.AddRange(listed);

        var assets = new SortedSet<string>(StringComparer.Ordinal);
        var pages = new List<DocsPage>();
        foreach (var (source, label, part) in order)
        {
            var document = documents[source];
            var url = UrlOf(source);
            foreach (var link in document.Descendants<LinkInline>())
            {
                link.Url = Rewrite(root, source, link, documents, headings, assets, problems);
            }

            var lead = string.Empty;
            if (document.FirstOrDefault() is HeadingBlock { Level: 1 } title)
            {
                document.Remove(title);
                if (document.FirstOrDefault() is ParagraphBlock first)
                {
                    document.Remove(first);
                    lead = Render(first);
                }
            }

            var body = Render(document)
                .Replace("<table>", "<div class=\"tbl\"><table>", StringComparison.Ordinal)
                .Replace("</table>", "</table></div>", StringComparison.Ordinal);
            pages.Add(new DocsPage(source, url, titles[source], label, part, lead, body, headings[source]));
        }

        return new DocsContent(pages, [.. assets], problems);
    }

    /// <summary>
    /// Writes the pages of <paramref name="content"/> into <paramref name="target"/>, one folder for
    /// each, with what they show and how they look. The target is emptied first.
    /// </summary>
    public static void Publish(string directory, DocsContent content, string target)
    {
        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }

        Directory.CreateDirectory(target);
        var layout = Resource("Layout.html");
        var folder = Path.GetFileName(Path.GetFullPath(directory));
        for (var index = 0; index < content.Pages.Count; index++)
        {
            var page = content.Pages[index];
            var docs = Up(page.Url);
            var previous = index > 0 ? content.Pages[index - 1] : null;
            var next = index + 1 < content.Pages.Count ? content.Pages[index + 1] : null;
            var html = new StringBuilder(layout)
                .Replace("{{title}}", Encode(page.Title))
                .Replace("{{description}}", Encode(PlainText(page.Lead)))
                .Replace("{{eyebrow}}", Encode(page.Section.Length == 0 ? "docs" : $"docs · {page.Section.ToLowerInvariant()}"))
                .Replace("{{heading}}", Encode(page.Title))
                .Replace("{{lead}}", page.Lead)
                .Replace("{{nav}}", Navigation(content.Pages, page))
                .Replace("{{previous}}", previous is null ? "<span></span>" : Turn(page, previous, "previous", "Before"))
                .Replace("{{next}}", next is null ? string.Empty : Turn(page, next, "next", "Next"))
                .Replace("{{edit}}", $"{Repository}/edit/main/{folder}/{page.Source}")
                .Replace("{{body}}", page.Body)
                .Replace("{{docs}}", docs)
                .Replace("{{site}}", docs + "../")
                .ToString();

            var file = Path.Combine(target, page.Url.Replace('/', Path.DirectorySeparatorChar), "index.html");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, html, new UTF8Encoding(false));
        }

        foreach (var asset in content.Assets)
        {
            var file = Path.Combine(target, asset.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.Copy(Path.Combine(directory, asset.Replace('/', Path.DirectorySeparatorChar)), file, overwrite: true);
        }

        File.WriteAllText(Path.Combine(target, "docs.css"), Resource("docs.css"), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(target, "docs.js"), Resource("docs.js"), new UTF8Encoding(false));
    }

    /// <summary>Where a file is on the website: a folder of its name, and the folder itself for a README.</summary>
    public static string UrlOf(string source)
    {
        var withoutExtension = source[..^".md".Length];
        if (withoutExtension == "README")
        {
            return string.Empty;
        }

        return withoutExtension.EndsWith("/README", StringComparison.Ordinal)
            ? withoutExtension[..^"README".Length]
            : withoutExtension + "/";
    }

    // What a link of a page leads to on the website. A page of the documentation becomes its folder,
    // a picture is taken along, and a file of the repository outside the documentation is shown by GitHub.
    private static string? Rewrite(
        string root,
        string source,
        LinkInline link,
        Dictionary<string, MarkdownDocument> documents,
        Dictionary<string, IReadOnlyList<DocsHeading>> headings,
        SortedSet<string> assets,
        List<string> problems)
    {
        var url = link.Url ?? string.Empty;
        if (url.Length == 0 || url.Contains("://", StringComparison.Ordinal) || url.StartsWith("mailto:", StringComparison.Ordinal))
        {
            return link.Url;
        }

        var fragment = url.Contains('#', StringComparison.Ordinal) ? url[(url.IndexOf('#', StringComparison.Ordinal) + 1)..] : string.Empty;
        var path = WithoutFragment(url);
        if (path.Length == 0)
        {
            if (headings[source].All(heading => heading.Id != fragment))
            {
                problems.Add($"{source}: the link #{fragment} names a heading this page does not have.");
            }

            return url;
        }

        var target = Resolve(source, path);
        if (target is null)
        {
            // It leaves the folder of the documentation: a file of the repository.
            var file = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(source) ?? string.Empty, path));
            var repository = Path.GetDirectoryName(root)!;
            var isDirectory = Directory.Exists(file);
            if (!isDirectory && !File.Exists(file))
            {
                problems.Add($"{source}: the link {url} leads to a file that is not there.");
                return url;
            }

            var relative = Path.GetRelativePath(repository, file).Replace('\\', '/');
            return $"{Repository}/{(isDirectory ? "tree" : "blob")}/main/{relative}{(fragment.Length > 0 ? "#" + fragment : string.Empty)}";
        }

        var up = Up(UrlOf(source));
        if (documents.ContainsKey(target))
        {
            if (fragment.Length > 0 && headings[target].All(heading => heading.Id != fragment))
            {
                problems.Add($"{source}: the link {url} names a heading that {target} does not have.");
            }

            var page = up + UrlOf(target);
            return (page.Length == 0 ? "./" : page) + (fragment.Length > 0 ? "#" + fragment : string.Empty);
        }

        if (!File.Exists(Path.Combine(root, target.Replace('/', Path.DirectorySeparatorChar))))
        {
            problems.Add($"{source}: the link {url} leads to a file that is not there.");
            return url;
        }

        assets.Add(target);
        return up + target;
    }

    // The file a path names from where a page is, from the folder of the documentation; null if it
    // leaves that folder.
    private static string? Resolve(string source, string path)
    {
        var segments = new List<string>(source.Split('/')[..^1]);
        foreach (var segment in path.Split('/'))
        {
            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
            }
            else if (segment is not ("." or ""))
            {
                segments.Add(Uri.UnescapeDataString(segment));
            }
        }

        return string.Join('/', segments);
    }

    private static string WithoutFragment(string? url)
    {
        var text = url ?? string.Empty;
        var at = text.IndexOf('#', StringComparison.Ordinal);
        return at < 0 ? text : text[..at];
    }

    // From a page back to the folder of the documentation.
    private static string Up(string url) => string.Concat(Enumerable.Repeat("../", url.Count(character => character == '/')));

    private static string Navigation(IReadOnlyList<DocsPage> pages, DocsPage current)
    {
        var up = Up(current.Url);
        var html = new StringBuilder();
        foreach (var group in pages.GroupBy(page => page.Section))
        {
            if (group.Key.Length > 0)
            {
                html.Append("    <p class=\"t\">").Append(Encode(group.Key)).Append("</p>\n");
            }

            html.Append("    <ol>\n");
            foreach (var page in group)
            {
                var href = up + page.Url;
                html.Append("      <li><a")
                    .Append(page == current ? " class=\"here\" aria-current=\"page\"" : string.Empty)
                    .Append(" href=\"").Append(href.Length == 0 ? "./" : href).Append("\">")
                    .Append(Encode(page.Label)).Append("</a>");
                var parts = page.Headings.Where(heading => heading.Level == 2).ToList();
                if (page == current && parts.Count > 1 && page.Source != IndexFile)
                {
                    html.Append("\n        <ol class=\"parts\">\n");
                    foreach (var part in parts)
                    {
                        html.Append("          <li><a href=\"#").Append(Uri.EscapeDataString(part.Id)).Append("\">").Append(Encode(part.Title)).Append("</a></li>\n");
                    }

                    html.Append("        </ol>\n      ");
                }

                html.Append("</li>\n");
            }

            html.Append("    </ol>\n");
        }

        return html.ToString();
    }

    private static string Turn(DocsPage from, DocsPage to, string kind, string word)
    {
        var href = Up(from.Url) + to.Url;
        return $"<a class=\"{kind}\" href=\"{(href.Length == 0 ? "./" : href)}\"><span>{word}</span>{Encode(to.Label)}</a>";
    }

    private static string Render(MarkdownObject markdown)
    {
        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.Render(markdown);
        writer.Flush();
        return writer.ToString();
    }

    // What a heading or a link says, without what marks it up.
    private static string TextOf(ContainerInline? inline)
    {
        if (inline is null)
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        foreach (var part in inline.Descendants())
        {
            switch (part)
            {
                case LiteralInline literal:
                    text.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    text.Append(code.Content);
                    break;
            }
        }

        return text.ToString();
    }

    private static string PlainText(string html)
    {
        var text = new StringBuilder();
        var inTag = false;
        foreach (var character in html)
        {
            if (character == '<')
            {
                inTag = true;
            }
            else if (character == '>')
            {
                inTag = false;
            }
            else if (!inTag)
            {
                text.Append(character == '\n' ? ' ' : character);
            }
        }

        return WebUtility.HtmlDecode(text.ToString()).Trim();
    }

    // Only what HTML reads as its own: letters of other languages and signs stay as they are written.
    private static string Encode(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not part of this program.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

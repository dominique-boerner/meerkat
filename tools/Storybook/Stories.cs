using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Meerkat.Storybook;

/// <summary>A component by itself: its name, the key of its theme if it has one, what it is, the rules for using it, and its XAML.</summary>
internal sealed record Component(string Name, string? Key, string Summary, IReadOnlyList<string> Rules, string Xaml);

/// <summary>A group of components: its name, what it is about, the rules for all of it, and an example of its components together.</summary>
internal sealed record StoryGroup(string Title, string Summary, IReadOnlyList<string> Rules, string Xaml, IReadOnlyList<Component> Components);

/// <summary>A component as it stands in an example, and the row it has in a table of states.</summary>
internal sealed record Variant(string Label, string Kind, string Xaml);

/// <summary>
/// Reads the stories, which are files in the folder "Stories" and built into this program. The
/// folder a file is in is its group and the name of the file is the component; "Overview" is the
/// group itself. A file begins with a comment that says what it shows, with a line "@rule" for
/// each rule and "@order" for its place, and goes on with the XAML of the example.
/// </summary>
internal static partial class Stories
{
    /// <summary>The story of a group itself, by the name of its file.</summary>
    public const string Overview = "Overview";

    private const string Folder = "Stories/";

    public static IReadOnlyList<StoryGroup> Read()
    {
        var assembly = typeof(Stories).Assembly;
        var files = new List<(string Path, string Text)>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            // The folders of a name are divided as on the system that built it.
            var path = name.Replace('\\', '/');
            if (path.StartsWith(Folder, StringComparison.Ordinal))
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
                files.Add((path[Folder.Length..], reader.ReadToEnd()));
            }
        }

        return Read(files);
    }

    /// <param name="files">The story files: the path of each below the folder of the stories, such as "Buttons/Chip.xml", and its text.</param>
    public static IReadOnlyList<StoryGroup> Read(IEnumerable<(string Path, string Text)> files)
    {
        var stories = new List<(string Group, string Name, Story Story)>();
        foreach (var (path, text) in files)
        {
            var parts = Path.ChangeExtension(path, null).Split('/');
            if (parts.Length != 2)
            {
                throw new InvalidOperationException($"The story {path} is not in the folder of a group.");
            }

            stories.Add((parts[0], parts[1], Parse(path, text)));
        }

        var groups = new List<(int Order, StoryGroup Group)>();
        foreach (var group in stories.GroupBy(story => story.Group, StringComparer.Ordinal))
        {
            var overview = group.Where(story => story.Name == Overview).Select(story => story.Story).FirstOrDefault()
                ?? throw new InvalidOperationException($"The group {group.Key} has no {Overview}.");
            var components = group.Where(story => story.Name != Overview)
                .OrderBy(story => story.Story.Order)
                .ThenBy(story => story.Name, StringComparer.Ordinal)
                .Select(story => new Component(story.Name, KeyOf(story.Name, story.Story.Xaml), story.Story.Summary, story.Story.Rules, story.Story.Xaml));
            groups.Add((overview.Order, new StoryGroup(group.Key, overview.Summary, overview.Rules, overview.Xaml, [.. components])));
        }

        return [.. groups.OrderBy(group => group.Order).ThenBy(group => group.Group.Title, StringComparer.Ordinal).Select(group => group.Group)];
    }

    /// <summary>
    /// The components of an example, one after the other: what stands in its panel, or the example
    /// itself when it is no panel. A panel within the panel is one component.
    /// </summary>
    public static IReadOnlyList<Variant> Variants(string xaml)
    {
        var root = XElement.Parse(xaml);
        XElement[] alone = [root];
        var parts = root.Name.LocalName == "StackPanel" ? root.Elements() : alone;
        return [.. parts.Select(part => new Variant(Label(part), part.Name.LocalName, Text(part)))];
    }

    /// <summary>Every key of the theme that some XAML names, in the order it names them.</summary>
    public static IReadOnlyList<string> Keys(string xaml) => [.. Key().Matches(xaml).Select(match => match.Value).Distinct()];

    private static Story Parse(string path, string text)
    {
        text = text.ReplaceLineEndings("\n").TrimStart('﻿');
        var head = Head().Match(text);
        if (!head.Success)
        {
            throw new InvalidOperationException($"The story {path} does not begin with a comment that says what it shows.");
        }

        var summary = new List<string>();
        var rules = new List<string>();
        var order = int.MaxValue;
        var inRule = false;
        foreach (var line in head.Groups[1].Value.Split('\n').Select(line => line.Trim()))
        {
            if (line.StartsWith("@rule ", StringComparison.Ordinal))
            {
                rules.Add(line[6..].Trim());
                inRule = true;
            }
            else if (line.StartsWith("@order ", StringComparison.Ordinal))
            {
                order = int.Parse(line[7..], CultureInfo.InvariantCulture);
                inRule = false;
            }
            else if (line.StartsWith('@'))
            {
                throw new InvalidOperationException($"The story {path} has a mark that is not known: {line}");
            }
            else if (line.Length == 0)
            {
                inRule = false;
            }
            else if (inRule)
            {
                // A rule goes on in the lines below it.
                rules[^1] += " " + line;
            }
            else
            {
                summary.Add(line);
            }
        }

        return new Story(string.Join(' ', summary), rules, order, text[(head.Index + head.Length)..].Trim());
    }

    // A component has a key when its example takes the theme of its name.
    private static string? KeyOf(string name, string xaml) =>
        Regex.IsMatch(xaml, $@"Overlay\.{Regex.Escape(name)}\b") ? "Overlay." + name : null;

    // What tells one of several apart: what it says.
    private static string Label(XElement element)
    {
        var said = (string?)element.Attribute("Content") ?? (string?)element.Attribute("Text") ?? (string?)element.Attribute("Title") ?? (string?)element.Attribute("PlaceholderText")
            ?? (string?)element.Attribute("Value") ?? (string?)element.Attribute("Label") ?? (string?)element.Attribute("Kind") ?? (string?)element.Elements().FirstOrDefault()?.Attribute("Text")
            ?? element.Name.LocalName;
        said = said.Length == 1 && said[0] > 127 ? "Icon" : said;
        return said.Length > 13 ? said[..12] + "…" : said;
    }

    // An icon is written by its code point, as in the file; as a character the editor could not show it.
    private static string Text(XElement element)
    {
        // A prefix is declared where the part begins: Avalonia takes a declaration nowhere else, and
        // written out by itself a part would declare it where it is first used, which may be within.
        var part = new XElement(element);
        var used = part.DescendantsAndSelf().Select(inner => inner.Name.Namespace)
            .Concat(part.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Name.Namespace))
            .Where(used => used != XNamespace.None)
            .Distinct();
        foreach (var name in used)
        {
            if (element.GetPrefixOfNamespace(name) is { Length: > 0 } prefix)
            {
                part.SetAttributeValue(XNamespace.Xmlns + prefix, name.NamespaceName);
            }
        }

        return NonAscii().Replace(part.ToString(), character => string.Create(CultureInfo.InvariantCulture, $"&#x{(int)character.Value[0]:X4};"));
    }

    [GeneratedRegex(@"\A\s*<!--(.*?)-->", RegexOptions.Singleline)]
    private static partial Regex Head();

    [GeneratedRegex(@"Overlay\.([A-Za-z]+)")]
    private static partial Regex Key();

    [GeneratedRegex(@"[^\u0000-\u007F]")]
    private static partial Regex NonAscii();

    /// <summary>A story file as it is written: what it says, its rules, its place among the others, and its XAML.</summary>
    private sealed record Story(string Summary, IReadOnlyList<string> Rules, int Order, string Xaml);
}

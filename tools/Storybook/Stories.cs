using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Meerkat.Storybook;

/// <summary>A component by itself: its name, the key of its theme if it has one, what the documentation says about it, and its XAML.</summary>
internal sealed record Component(string Name, string? Key, string Summary, string Xaml);

/// <summary>A group of components: its heading on the page of the documentation, its example, and what the page says below it.</summary>
internal sealed record StoryGroup(string Title, string Xaml, string Notes, IReadOnlyList<Component> Components)
{
    /// <summary>The first thing the page says about the group.</summary>
    public string Summary => Notes.Split("\n\n")[0].Replace("•  ", string.Empty, StringComparison.Ordinal);
}

/// <summary>A component as it stands in an example, and the row it has in a table of states.</summary>
internal sealed record Variant(string Label, string Kind, string Xaml);

/// <summary>
/// Reads the stories from the page "Components" of the documentation, which is built into this
/// program. A section with an example in XAML is a group, and every component of the example is a
/// story of its own, so nothing is written twice.
/// </summary>
internal static partial class Stories
{
    public static IReadOnlyList<StoryGroup> Read()
    {
        using var stream = typeof(Stories).Assembly.GetManifestResourceStream("components.md")
            ?? throw new InvalidOperationException("The page of the components is not built in.");
        using var reader = new StreamReader(stream);
        return Read(reader.ReadToEnd());
    }

    public static IReadOnlyList<StoryGroup> Read(string page)
    {
        var groups = new List<StoryGroup>();
        foreach (var section in Sections().Split(page.ReplaceLineEndings("\n")).Skip(1))
        {
            var example = Example().Match(section);
            if (!example.Success)
            {
                continue;
            }

            var title = section[..section.IndexOf('\n')].Trim();
            var xaml = example.Groups[1].Value;
            var notes = Plain(section[(example.Index + example.Length)..]);
            groups.Add(new StoryGroup(title, xaml, notes, [.. Components(xaml, notes)]));
        }

        return groups;
    }

    /// <summary>The components that stand in the panels of some XAML, one after the other.</summary>
    public static IReadOnlyList<Variant> Variants(string xaml)
    {
        var found = new List<(string Name, XElement Part, XElement Panel)>();
        Walk(XElement.Parse(xaml), null, found);
        return [.. found.Select(part => new Variant(Label(part.Part), part.Part.Name.LocalName, Text(part.Part)))];
    }

    /// <summary>What some text says, one sentence after the other; a point of a list is one.</summary>
    public static IReadOnlyList<string> Sentences(string text) =>
        [.. Sentence().Split(text.Replace("•  ", string.Empty, StringComparison.Ordinal).Replace('\n', ' ')).Select(sentence => sentence.Trim()).Where(sentence => sentence.Length > 0)];

    /// <summary>Every key of the theme that some XAML names, in the order it names them.</summary>
    public static IReadOnlyList<string> Keys(string xaml) => [.. Key().Matches(xaml).Select(match => match.Value).Distinct()];

    /// <summary>
    /// The components of an example by the key of their theme or else by their kind. Those of one
    /// name are one component, laid out as the panel they stood in lays them out.
    /// </summary>
    private static IEnumerable<Component> Components(string xaml, string notes)
    {
        var found = new List<(string Name, XElement Part, XElement Panel)>();
        Walk(XElement.Parse(xaml), null, found);
        foreach (var named in found.GroupBy(part => part.Name))
        {
            var panel = new XElement("StackPanel", named.First().Panel.Attributes(), named.Select(part => part.Part));
            var first = named.First().Part;
            var key = Key().Match((string?)first.Attribute("Theme") ?? (first.Name.LocalName == "Border" ? (string?)first.Attribute("Background") : null) ?? string.Empty);
            yield return new Component(named.Key, key.Success ? key.Value : null, About(named.Key, notes), Text(panel));
        }
    }

    private static void Walk(XElement element, XElement? panel, List<(string Name, XElement Part, XElement Panel)> found)
    {
        if (element.Name.LocalName == "StackPanel")
        {
            foreach (var child in element.Elements())
            {
                Walk(child, element, found);
            }
        }
        else if (panel is not null)
        {
            found.Add((NameOf(element), element, panel));
        }
    }

    // A surface is known by its colour, as it has no theme.
    private static string NameOf(XElement element)
    {
        var key = Key().Match((string?)element.Attribute("Theme") ?? string.Empty);
        if (!key.Success && element.Name.LocalName == "Border")
        {
            key = Key().Match((string?)element.Attribute("Background") ?? string.Empty);
        }

        return key.Success ? key.Groups[1].Value : element.Name.LocalName;
    }

    // What tells one of several apart: what it says.
    private static string Label(XElement element)
    {
        var said = (string?)element.Attribute("Content") ?? (string?)element.Attribute("Text") ?? (string?)element.Attribute("PlaceholderText") ?? (string?)element.Attribute("Watermark")
            ?? (string?)element.Attribute("Value") ?? (string?)element.Elements().FirstOrDefault()?.Attribute("Text") ?? element.Name.LocalName;
        said = said.Length == 1 && said[0] > 127 ? "Icon" : said;
        return said.Length > 13 ? said[..12] + "…" : said;
    }

    // An icon is written by its code point, as on the page; as a character the editor could not show it.
    private static string Text(XElement element) =>
        Broken(NonAscii().Replace(element.ToString(), character => string.Create(CultureInfo.InvariantCulture, $"&#x{(int)character.Value[0]:X4};")));

    /// <summary>A line that is too long for the panel it is read in has its attributes one below the other, as the page writes them.</summary>
    private static string Broken(string xaml)
    {
        const int Room = 46;
        var lines = xaml.Split('\n').Select(line =>
        {
            var element = Element().Match(line);
            var attributes = Attribute().Matches(line);
            if (line.Length <= Room || !element.Success || attributes.Count < 2)
            {
                return line;
            }

            // Beside the name of the element when that fits, and else below it.
            var beside = element.Groups[1].Length + element.Groups[2].Length + 1;
            var fits = attributes.All(attribute => beside + attribute.Length <= Room);
            var indent = new string(' ', fits ? beside : element.Groups[1].Length + 2);
            return element.Groups[1].Value + element.Groups[2].Value + (fits ? " " : "\n" + indent)
                + string.Join("\n" + indent, attributes.Select(attribute => attribute.Value)) + element.Groups[3].Value;
        });
        return string.Join('\n', lines);
    }

    /// <summary>The sentences below the example that speak of a component, by its key or its name.</summary>
    private static string About(string name, string notes)
    {
        var sentences = Sentence().Split(notes.Replace("•  ", string.Empty, StringComparison.Ordinal).Replace('\n', ' '))
            .Where(sentence => Regex.IsMatch(sentence, $@"\b{Regex.Escape(name)}\b"));
        return string.Join(' ', sentences.Select(sentence => sentence.Trim())).Trim();
    }

    /// <summary>What the page says below an example, without the marks of Markdown.</summary>
    private static string Plain(string markdown)
    {
        var text = Link().Replace(markdown, "$1").Replace("`", string.Empty, StringComparison.Ordinal).Replace("*", string.Empty, StringComparison.Ordinal);
        var paragraphs = new List<string>();
        foreach (var paragraph in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var items = ("\n" + paragraph).Split("\n- ", StringSplitOptions.RemoveEmptyEntries).Select(item => Spaces().Replace(item, " ").Trim());
            paragraphs.AddRange(paragraph.StartsWith('-') ? items.Select(item => "•  " + item) : [string.Join(' ', items)]);
        }

        return string.Join("\n\n", paragraphs);
    }

    [GeneratedRegex(@"^## ", RegexOptions.Multiline)]
    private static partial Regex Sections();

    [GeneratedRegex(@"```xml\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex Example();

    [GeneratedRegex(@"Overlay\.([A-Za-z]+)")]
    private static partial Regex Key();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"[^\u0000-\u007F]")]
    private static partial Regex NonAscii();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // An element on a line of its own: how deep it stands, its name, and how it ends.
    [GeneratedRegex(@"^(\s*)(<[A-Za-z][\w.:]*)\s.*?(\s?/?>)$")]
    private static partial Regex Element();

    [GeneratedRegex(@"[A-Za-z][\w.:]*=""[^""]*""")]
    private static partial Regex Attribute();

    [GeneratedRegex(@"(?<=[.:;])\s+(?=[A-Z])")]
    private static partial Regex Sentence();
}

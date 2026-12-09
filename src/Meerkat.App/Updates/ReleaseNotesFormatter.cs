using System.Text.RegularExpressions;
using Avalonia;

namespace Meerkat.App.Updates;

/// <summary>A heading, a point or a paragraph of release notes, as the settings draw it.</summary>
/// <param name="Text">The text without its Markdown.</param>
/// <param name="Level">How deep a point is nested; 0 for one of the first level.</param>
public sealed record ReleaseNoteLine(string Text, bool IsHeading, bool IsBullet, int Level)
{
    public Thickness Indent => new(Level * 16, 0, 0, 0);
}

/// <summary>Turns the Markdown of a GitHub release into text that reads well without a Markdown renderer.</summary>
public static partial class ReleaseNotesFormatter
{
    private const string Bullet = "•  ";

    /// <summary>
    /// The notes as headings, points and paragraphs. A point that the Markdown breaks over several lines
    /// is one point here, so that it wraps where the window ends and not where the file did.
    /// </summary>
    public static IReadOnlyList<ReleaseNoteLine> ToLines(string markdown)
    {
        var lines = new List<ReleaseNoteLine>();
        var isOpen = false;
        foreach (var rawLine in markdown.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var text = line.Trim();

            // The compare link GitHub appends is noise next to the "full release notes" link.
            if (text.Length == 0 || text.Contains("Full Changelog", StringComparison.OrdinalIgnoreCase))
            {
                isOpen = false;
                continue;
            }

            if (text.StartsWith('#'))
            {
                lines.Add(new ReleaseNoteLine(StripInlineMarkup(text.TrimStart('#').Trim()), IsHeading: true, IsBullet: false, 0));
                isOpen = false;
            }
            else if (TryGetBulletText(text, out var bulletText))
            {
                var indent = line.Length - line.TrimStart().Length;
                lines.Add(new ReleaseNoteLine(bulletText, IsHeading: false, IsBullet: true, indent >= 2 ? 1 : 0));
                isOpen = true;
            }
            else if (isOpen)
            {
                lines[^1] = lines[^1] with { Text = $"{lines[^1].Text} {StripInlineMarkup(text)}" };
            }
            else
            {
                lines.Add(new ReleaseNoteLine(StripInlineMarkup(text), IsHeading: false, IsBullet: false, 0));
                isOpen = true;
            }
        }

        return lines;
    }

    public static string ToPlainText(string markdown)
    {
        var lines = new List<string>();
        foreach (var rawLine in markdown.Split('\n'))
        {
            var line = rawLine.Trim();

            // The compare link GitHub appends is noise next to the "full release notes" link.
            if (line.Contains("Full Changelog", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (TryGetBulletText(line, out var bulletText))
            {
                line = Bullet + bulletText;
            }
            else
            {
                line = StripInlineMarkup(line.TrimStart('#').Trim());
            }

            // Collapse runs of blank lines.
            if (line.Length > 0 || (lines.Count > 0 && lines[^1].Length > 0))
            {
                lines.Add(line);
            }
        }

        return string.Join(Environment.NewLine, lines).Trim();
    }

    public static IReadOnlyList<string> GetHighlights(string markdown, int maximum) =>
        [.. markdown.Split('\n')
            .Select(line => TryGetBulletText(line.Trim(), out var text) ? text : null)
            .OfType<string>()
            .Take(maximum)];

    private static bool TryGetBulletText(string line, out string text)
    {
        if (line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("- ", StringComparison.Ordinal))
        {
            text = StripInlineMarkup(line[2..].Trim());
            return text.Length > 0;
        }

        text = string.Empty;
        return false;
    }

    private static string StripInlineMarkup(string text) =>
        Emphasis().Replace(Link().Replace(text, "$1"), "$1")
            .Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal);

    // [text](address): the text is what is read.
    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial Regex Link();

    // *text*, but not the ** of bold, which goes afterwards.
    [GeneratedRegex(@"(?<!\*)\*(?!\*)([^*\n]+?)(?<!\*)\*(?!\*)")]
    private static partial Regex Emphasis();
}

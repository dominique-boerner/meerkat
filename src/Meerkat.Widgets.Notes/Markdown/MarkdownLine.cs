using System.Text.RegularExpressions;

namespace Meerkat.Widgets.Notes.Markdown;

public enum LineKind
{
    Plain,
    Bullet,
    Task,

    /// <summary>A list item that starts with a time of day, as quick notes do.</summary>
    Timed,

    /// <summary>A line that starts with ">": what somebody else said or wrote.</summary>
    Quote,
}

/// <summary>One line of a text block, split into what its marker means and the text that follows.</summary>
public sealed partial record MarkdownLine(LineKind Kind, string Text, bool IsDone = false, string? Time = null)
{
    public static MarkdownLine Parse(string line)
    {
        if (QuotePattern().Match(line) is { Success: true } quote)
        {
            return new MarkdownLine(LineKind.Quote, quote.Groups[1].Value.Trim());
        }

        if (TaskPattern().Match(line) is { Success: true } task)
        {
            return new MarkdownLine(LineKind.Task, task.Groups[3].Value, IsDone: task.Groups[2].Value != " ");
        }

        if (TimedPattern().Match(line) is { Success: true } timed)
        {
            return new MarkdownLine(LineKind.Timed, timed.Groups[2].Value, Time: timed.Groups[1].Value);
        }

        return BulletPattern().Match(line) is { Success: true } bullet
            ? new MarkdownLine(LineKind.Bullet, bullet.Groups[1].Value)
            : new MarkdownLine(LineKind.Plain, line.Trim());
    }

    public static bool IsTask(string line) => TaskPattern().IsMatch(line);

    /// <summary>Checks or unchecks a task line; any other line is returned unchanged.</summary>
    public static string ToggleTask(string line) => TaskPattern().Replace(
        line,
        match => $"{match.Groups[1].Value}[{(match.Groups[2].Value == " " ? "x" : " ")}] {match.Groups[3].Value}");

    [GeneratedRegex(@"^(\s*[-*+] )\[([ xX])\] ?(.*)$")]
    private static partial Regex TaskPattern();

    [GeneratedRegex(@"^\s*[-*+] (\d{1,2}:\d{2}) (.*)$")]
    private static partial Regex TimedPattern();

    [GeneratedRegex(@"^\s*[-*+] (.*)$")]
    private static partial Regex BulletPattern();

    // One marker, with or without a blank after it. A second one, for a quote within a quote, stays in the text as it is written.
    [GeneratedRegex(@"^\s*> ?(.*)$")]
    private static partial Regex QuotePattern();
}

[Flags]
public enum InlineStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Code = 4,
}

/// <param name="Link">Where the run leads when it is clicked; null for what is only text.</param>
public sealed record InlineRun(string Text, InlineStyle Style, NoteLink? Link = null);

public static partial class MarkdownInline
{
    // What an address in running text does not end with, though the sentence around it may.
    private static readonly char[] SentenceEnd = ['.', ',', ';', ':', '!', '?', '\'', '"'];

    /// <summary>
    /// Splits a line into runs for inline code, bold and italic text and for links to notes and to
    /// websites; everything else stays literal.
    /// </summary>
    public static IReadOnlyList<InlineRun> Parse(string text)
    {
        var runs = new List<InlineRun>();
        Parse(text, InlineStyle.None, runs);
        return runs;
    }

    private static void Parse(string text, InlineStyle style, List<InlineRun> runs)
    {
        var position = 0;
        foreach (Match match in InlinePattern().Matches(text))
        {
            if (match.Index > position)
            {
                runs.Add(new InlineRun(text[position..match.Index], style));
            }

            position = match.Index + match.Length;
            if (match.Groups["code"].Success)
            {
                runs.Add(new InlineRun(match.Groups["code"].Value, style | InlineStyle.Code));
            }
            else if (match.Groups["note"].Success)
            {
                var (link, shown) = NoteLink.ReadNote(match.Groups["note"].Value);
                runs.Add(link.Target.Length > 0 ? new InlineRun(shown, style, link) : new InlineRun(match.Value, style));
            }
            else if (match.Groups["address"].Success)
            {
                runs.Add(new InlineRun(match.Groups["text"].Value.Trim(), style, new NoteLink(LinkKind.Web, match.Groups["address"].Value)));
            }
            else if (match.Groups["bare"].Success)
            {
                var address = TrimSentence(match.Groups["bare"].Value);
                runs.Add(new InlineRun(address, style, new NoteLink(LinkKind.Web, address)));
                position = match.Index + address.Length;
            }
            else if (match.Groups["bold"].Success)
            {
                // What is bold or italic may hold a link, which is then both.
                Parse(match.Groups["bold"].Value, style | InlineStyle.Bold, runs);
            }
            else
            {
                Parse(match.Groups["italic"].Value, style | InlineStyle.Italic, runs);
            }
        }

        if (position < text.Length)
        {
            runs.Add(new InlineRun(text[position..], style));
        }
    }

    // "See https://example.org/page." ends with a full stop that is not part of the address, and
    // "(https://example.org)" with a bracket that is not, unless the address opens one itself.
    private static string TrimSentence(string address)
    {
        var end = address.Length;
        while (end > 0 && (Array.IndexOf(SentenceEnd, address[end - 1]) >= 0
            || (address[end - 1] == ')' && !address.AsSpan(0, end).Contains('('))))
        {
            end--;
        }

        return address[..end];
    }

    // Underscores are not treated as emphasis: they are far more common in identifiers than in prose here.
    // Code comes first, so that what looks like a link in it stays what was written.
    [GeneratedRegex(
        @"`(?<code>[^`]+)`" +
        @"|\[\[(?<note>[^\[\]\n]+)\]\]" +
        @"|\[(?<text>[^\[\]\n]+)\]\((?<address>https?://[^\s()]+(?:\([^\s()]*\)[^\s()]*)*)\)" +
        @"|(?<![\w/])(?<bare>https?://[^\s<>\[\]]+)" +
        @"|\*\*(?<bold>\S(?:.*?\S)?)\*\*" +
        @"|\*(?<italic>\S(?:.*?\S)?)\*")]
    private static partial Regex InlinePattern();
}

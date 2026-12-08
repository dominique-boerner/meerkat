using System.Text.RegularExpressions;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Widgets.Notes.Markdown;

public enum LinkKind
{
    /// <summary>Another note, written as [[Name]].</summary>
    Note,

    /// <summary>A website, written as [text](https://…) or as the address alone.</summary>
    Web,
}

/// <summary>Where a piece of a line leads when it is clicked.</summary>
/// <param name="Target">The note as it is written between the brackets, or the address of the website.</param>
/// <param name="Heading">The heading of the note the link names after "#"; null if it names none.</param>
public sealed record NoteLink(LinkKind Kind, string Target, string? Heading = null)
{
    /// <summary>What a link to a note shows where it has no text of its own: the title of the note, without its folders.</summary>
    public static string Title(string target) => NotePath.Leaf(target.Trim().Trim(NotePath.Separator));

    /// <summary>
    /// Reads what stands between the brackets of [[…]]: the note, "#" and a heading in it, "|" and the text to show.
    /// </summary>
    public static (NoteLink Link, string Text) ReadNote(string inner)
    {
        var bar = inner.IndexOf('|', StringComparison.Ordinal);
        var target = (bar < 0 ? inner : inner[..bar]).Trim();
        var shown = bar < 0 ? null : inner[(bar + 1)..].Trim();
        var hash = target.IndexOf('#', StringComparison.Ordinal);
        var heading = hash < 0 ? null : target[(hash + 1)..].Trim();
        var note = (hash < 0 ? target : target[..hash]).Trim();
        return (
            new NoteLink(LinkKind.Note, note, heading is { Length: > 0 } ? heading : null),
            shown is { Length: > 0 } ? shown : Title(note));
    }

    /// <summary>
    /// What takes the place of a selection that something is pasted over. An address that is pasted
    /// over words makes them a link to it; anything else replaces them, as pasting does.
    /// </summary>
    public static string PasteOver(string selected, string pasted)
    {
        var address = pasted.Trim();
        var words = selected.Trim();
        var isAddress = address.Length > 0
            && !address.Any(char.IsWhiteSpace)
            && address.IndexOfAny(['(', ')']) < 0
            && new NoteLink(LinkKind.Web, address).Address is not null;

        // Words that are an address or a link already are meant to be replaced.
        var canBeText = words.Length > 0
            && words.IndexOfAny(['[', ']', '\n']) < 0
            && !words.Contains("://", StringComparison.Ordinal);
        return isAddress && canBeText ? $"[{words}]({address})" : pasted;
    }

    /// <summary>The address of a link to a website, if it is one a browser is opened for; null otherwise.</summary>
    public Uri? Address =>
        Kind == LinkKind.Web
        && Uri.TryCreate(Target, UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? address
            : null;
}

/// <summary>How a note begins, shown before a link to it is followed.</summary>
/// <param name="Name">The path of the note.</param>
/// <param name="Folder">The folders the note is in; empty at the top level.</param>
/// <param name="Text">Its first lines, without the signs of Markdown at their start; empty for a note without text.</param>
public sealed record NotePreview(string Name, string Title, string Folder, string Text);

/// <summary>
/// The notes a link can lead to, as they are at one moment, seen from the note that is open. A link
/// names a note by its title, as in other tools that keep notes in a folder; where two notes in
/// different folders have the same title, it names the folders as well.
/// </summary>
public sealed partial class NoteLinks
{
    private readonly IReadOnlyList<string> _names;
    private readonly string _from;
    private readonly Func<string, string?>? _read;

    // How much of a note is shown before a link to it is followed.
    private const int PreviewLines = 6;
    private const int PreviewWidth = 90;

    /// <param name="names">The notes that exist, by their paths.</param>
    /// <param name="from">The note the links are in.</param>
    /// <param name="read">Reads the text of a note, to show how it begins; without it no note is shown.</param>
    public NoteLinks(IEnumerable<string> names, string from, Func<string, string?>? read = null)
    {
        _names = [.. names.Order(StringComparer.OrdinalIgnoreCase)];
        _from = from;
        _read = read;
    }

    /// <summary>No note at all: every link to a note leads nowhere yet.</summary>
    public static NoteLinks None { get; } = new([], NotePath.Root);

    /// <summary>
    /// The note a link leads to; null if there is none yet. A title without folders is looked for in
    /// the folder of the open note first, then anywhere, so a link keeps working when its note moves.
    /// </summary>
    public string? Resolve(string target)
    {
        var wanted = target.Trim().Trim(NotePath.Separator);
        if (wanted.Length == 0)
        {
            return null;
        }

        if (IsPath(target))
        {
            return _names.FirstOrDefault(name => Same(name, wanted));
        }

        var here = NotePath.Combine(NotePath.Folder(_from), wanted);
        return _names.FirstOrDefault(name => Same(name, here))
            ?? _names.FirstOrDefault(name => Same(NotePath.Leaf(name), wanted));
    }

    /// <summary>
    /// What a note begins with, to show before a link to it is followed: null if the link leads
    /// nowhere yet or the note cannot be read. The text is empty for a note without any.
    /// </summary>
    public NotePreview? Preview(string target)
    {
        if (Resolve(target) is not { } name || _read is null)
        {
            return null;
        }

        string? text;
        try
        {
            text = _read(name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var lines = new List<string>();
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            // What a line is, a heading or a task, is not said: it would only be signs here.
            var line = raw.TrimEnd('\r');
            var shown = MarkdownDocument.IsFence(line) ? string.Empty : HeadingPattern().Replace(MarkdownLine.Parse(line).Text, string.Empty).Trim();
            if (shown.Length > 0)
            {
                lines.Add(shown.Length > PreviewWidth ? shown[..PreviewWidth].TrimEnd() + "…" : shown);
            }

            if (lines.Count == PreviewLines)
            {
                break;
            }
        }

        return new NotePreview(name, NotePath.Leaf(name), NotePath.Folder(name), string.Join('\n', lines));
    }

    /// <summary>Whether the link leads to a note that exists.</summary>
    public bool Exists(NoteLink link) => link.Kind == LinkKind.Note && Resolve(link.Target) is not null;

    /// <summary>
    /// What to write between the brackets to name a note: its title, or its path where another note
    /// has the same title, unless it is the one next to the open note, which a title finds first. A
    /// note that is in no folder is then named with the separator before its title.
    /// </summary>
    public string Write(string name)
    {
        var title = NotePath.Leaf(name);
        var isHere = Same(NotePath.Combine(NotePath.Folder(_from), title), name);
        var isOnly = _names.Count(other => Same(NotePath.Leaf(other), title)) <= 1;
        return isHere || isOnly ? title
            : name.Contains(NotePath.Separator) ? name
            : NotePath.Separator + name;
    }

    /// <summary>
    /// Where a note is created that a link names and that is not there yet: in the folders the link
    /// names, or next to the open note.
    /// </summary>
    public string? Place(string target)
    {
        var wanted = target.Trim().Trim(NotePath.Separator);
        var name = IsPath(target) ? wanted : NotePath.Combine(NotePath.Folder(_from), wanted);
        return NotePath.IsValid(name) ? name : null;
    }

    /// <summary>
    /// Writes a note anew with other names in its links to notes: for each of them
    /// <paramref name="rename"/> is asked with what is written for the note, and answers what to write
    /// instead, or null to leave the link as it is. A heading and the text of a link are kept, and so
    /// is whatever stands in code, where brackets are not links.
    /// </summary>
    public static string Retarget(string text, Func<string, string?> rename)
    {
        if (!text.Contains("[[", StringComparison.Ordinal))
        {
            return text;
        }

        var lines = text.Split('\n');
        var inCode = false;
        for (var index = 0; index < lines.Length; index++)
        {
            if (MarkdownDocument.IsFence(lines[index]))
            {
                inCode = !inCode;
            }
            else if (!inCode)
            {
                lines[index] = LinkPattern().Replace(lines[index], match =>
                {
                    var inner = match.Groups["note"];
                    if (!inner.Success)
                    {
                        return match.Value;
                    }

                    // The note is named up to the heading or the text, whichever comes first.
                    var end = inner.Value.IndexOfAny(['#', '|']);
                    var written = end < 0 ? inner.Value : inner.Value[..end];
                    var target = written.Trim();
                    return target.Length > 0 && rename(target) is { } renamed
                        ? $"[[{written.Replace(target, renamed, StringComparison.Ordinal)}{inner.Value[written.Length..]}]]"
                        : match.Value;
                });
            }
        }

        return string.Join('\n', lines);
    }

    /// <summary>
    /// The links to notes in a text, each with what is written for the note and the line it is in.
    /// What stands in code is left out, as brackets are no links there.
    /// </summary>
    public static IEnumerable<(string Target, string Line)> Find(string text)
    {
        if (!text.Contains("[[", StringComparison.Ordinal))
        {
            yield break;
        }

        var inCode = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (MarkdownDocument.IsFence(line))
            {
                inCode = !inCode;
                continue;
            }

            if (inCode)
            {
                continue;
            }

            foreach (Match match in LinkPattern().Matches(line))
            {
                if (match.Groups["note"].Success && NoteLink.ReadNote(match.Groups["note"].Value).Link is { Target.Length: > 0 } link)
                {
                    yield return (link.Target, line);
                }
            }
        }
    }

    // A path names the folders of a note, or says with a separator at its start that it is in none.
    private static bool IsPath(string target) => target.Trim().Contains(NotePath.Separator);

    // Titles are told apart as files are on Windows and by the picker: whatever the letter case.
    private static bool Same(string name, string other) => string.Equals(name, other, StringComparison.OrdinalIgnoreCase);

    // Inline code comes first, so that what looks like a link in it stays what was written.
    [GeneratedRegex(@"`[^`]+`|\[\[(?<note>[^\[\]\n]+)\]\]")]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"^#{1,6}\s+")]
    private static partial Regex HeadingPattern();
}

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

/// <summary>
/// The notes a link can lead to, as they are at one moment, seen from the note that is open. A link
/// names a note by its title, as in other tools that keep notes in a folder; where two notes in
/// different folders have the same title, it names the folders as well.
/// </summary>
public sealed class NoteLinks
{
    private readonly IReadOnlyList<string> _names;
    private readonly string _from;

    /// <param name="names">The notes that exist, by their paths.</param>
    /// <param name="from">The note the links are in.</param>
    public NoteLinks(IEnumerable<string> names, string from)
    {
        _names = [.. names.Order(StringComparer.OrdinalIgnoreCase)];
        _from = from;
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

        if (wanted.Contains(NotePath.Separator))
        {
            return _names.FirstOrDefault(name => Same(name, wanted));
        }

        var here = NotePath.Combine(NotePath.Folder(_from), wanted);
        return _names.FirstOrDefault(name => Same(name, here))
            ?? _names.FirstOrDefault(name => Same(NotePath.Leaf(name), wanted));
    }

    /// <summary>Whether the link leads to a note that exists.</summary>
    public bool Exists(NoteLink link) => link.Kind == LinkKind.Note && Resolve(link.Target) is not null;

    /// <summary>
    /// What to write between the brackets to name a note: its title, or its path where another note
    /// has the same title and the title alone would lead there.
    /// </summary>
    public string Write(string name) =>
        Resolve(NotePath.Leaf(name)) is { } found && Same(found, name) ? NotePath.Leaf(name) : name;

    /// <summary>
    /// Where a note is created that a link names and that is not there yet: in the folders the link
    /// names, or next to the open note.
    /// </summary>
    public string? Place(string target)
    {
        var wanted = target.Trim().Trim(NotePath.Separator);
        var name = wanted.Contains(NotePath.Separator) ? wanted : NotePath.Combine(NotePath.Folder(_from), wanted);
        return NotePath.IsValid(name) ? name : null;
    }

    // Titles are told apart as files are on Windows and by the picker: whatever the letter case.
    private static bool Same(string name, string other) => string.Equals(name, other, StringComparison.OrdinalIgnoreCase);
}

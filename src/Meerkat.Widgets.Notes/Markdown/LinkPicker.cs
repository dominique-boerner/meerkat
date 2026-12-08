using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Widgets.Notes.Markdown;

/// <summary>A note that is offered while a link is being typed.</summary>
/// <param name="Name">The path of the note.</param>
/// <param name="Title">What the row shows: the title of the note.</param>
/// <param name="Folder">The folders the note is in, to tell notes with the same title apart.</param>
/// <param name="IsNew">True for the row that creates a note with the title that was typed.</param>
public sealed record LinkSuggestion(string Name, string Title, string Folder, bool IsNew = false);

/// <summary>What is being typed after "[[" in a text field, and which notes fit it.</summary>
public static class LinkPicker
{
    /// <summary>How many notes are offered at once.</summary>
    public const int Limit = 8;

    // A title that long is no title any more: the brackets were opened for something else.
    private const int LongestQuery = 80;

    /// <summary>
    /// The link that is being typed at the caret: where its brackets open and what stands between them
    /// and the caret. Null if the caret is not in an open link, or past the note in it, where a
    /// heading or the text of the link is written.
    /// </summary>
    public static (int Start, string Query)? QueryAt(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        for (var index = caret - 1; index >= 1 && caret - index <= LongestQuery + 1; index--)
        {
            var character = text[index];
            if (character is '\n' or '\r' or ']' or '|' or '#' or '`')
            {
                return null;
            }

            if (character == '[' && text[index - 1] == '[')
            {
                return (index - 1, text[(index + 1)..caret]);
            }

            if (character == '[')
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// The notes that fit what was typed, the best first: a title that starts with it before one that
    /// has it somewhere, and that before one that only has its letters in this order. Without anything
    /// typed the notes come as they were given. Last comes the row that creates a note, unless one
    /// has exactly this title.
    /// </summary>
    /// <param name="names">The notes that exist, in the order to offer them in.</param>
    /// <param name="from">The note the link is written in, which is not offered.</param>
    public static IReadOnlyList<LinkSuggestion> Suggest(IEnumerable<string> names, string from, string query)
    {
        var typed = query.Trim();
        var found = names
            .Where(name => !string.Equals(name, from, StringComparison.OrdinalIgnoreCase))
            .Select((name, order) => (Name: name, Order: order, Rank: Rank(name, typed)))
            .Where(note => note.Rank is not null)
            .OrderBy(note => note.Rank)
            .ThenBy(note => note.Order)
            .Take(Limit)
            .Select(note => new LinkSuggestion(note.Name, NotePath.Leaf(note.Name), NotePath.Folder(note.Name)))
            .ToList();

        var links = new NoteLinks(names, from);
        if (typed.Length > 0 && links.Resolve(typed) is null && links.Place(typed) is { } place)
        {
            found.Add(new LinkSuggestion(place, NotePath.Leaf(place), NotePath.Folder(place), IsNew: true));
        }

        return found;
    }

    /// <summary>
    /// Puts a link where one was being typed: in place of the open brackets and what follows them up to
    /// the caret, and of brackets that close them already.
    /// </summary>
    /// <returns>The text with the link, and where the caret is after it.</returns>
    public static (string Text, int Caret) Insert(string text, int start, int caret, string target)
    {
        var end = text.AsSpan(caret).StartsWith("]]") ? caret + 2 : caret;
        var link = $"[[{target}]]";
        return (string.Concat(text.AsSpan(0, start), link, text.AsSpan(end)), start + link.Length);
    }

    // The lower, the better it fits; null if it does not fit at all.
    private static int? Rank(string name, string typed)
    {
        if (typed.Length == 0)
        {
            return 0;
        }

        var title = NotePath.Leaf(name);
        var at = title.IndexOf(typed, StringComparison.OrdinalIgnoreCase);
        return at switch
        {
            0 when title.Length == typed.Length => 0,
            0 => 1,
            > 0 when !char.IsLetterOrDigit(title[at - 1]) => 2,
            > 0 => 3,
            _ when HasInOrder(title, typed) => 4,
            _ when name.Contains(typed, StringComparison.OrdinalIgnoreCase) => 5,
            _ => null,
        };
    }

    // "rdm" finds "Roadmap": the letters that were typed, in this order, with others between them.
    private static bool HasInOrder(string text, string typed)
    {
        var next = 0;
        foreach (var character in text)
        {
            if (next < typed.Length && char.ToUpperInvariant(character) == char.ToUpperInvariant(typed[next]))
            {
                next++;
            }
        }

        return next == typed.Length;
    }
}

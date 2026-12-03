namespace Meerkat.Abstractions.Notes;

/// <summary>
/// A note of the Notes widget, as a plugin gets to see it. Notes are Markdown files, so the file is
/// all it takes to read or change one; the widget notices a change on its own.
/// </summary>
/// <param name="Title">The title of the note, which is the name of its file without the extension.</param>
/// <param name="Folder">The folders the note is in below the folder of the notes, with "/" between them; empty at the top level.</param>
/// <param name="FilePath">The full path of the file. The widget wrote what was being edited before it handed this out.</param>
public sealed record NoteContext(string Title, string Folder, string FilePath);

/// <summary>
/// An entry a plugin added to the menu of a note, as the Notes widget sees it: a line to show in the
/// menu, and what to do when it is chosen.
/// </summary>
public sealed class NoteMenuEntry
{
    /// <summary>Identifies the entry among those offered for the note.</summary>
    public required string Id { get; init; }

    /// <summary>What the entry says.</summary>
    public required string Label { get; init; }

    /// <summary>The plugin that added the entry, to say whose it is.</summary>
    public required string Owner { get; init; }

    /// <summary>
    /// Does what the entry says and returns how it went. It never throws; an entry that failed says so
    /// in its result. Call it on the UI thread.
    /// </summary>
    public required Func<CancellationToken, Task<WidgetActionResult>> Run { get; init; }
}

/// <summary>What the Notes widget opens to plugins.</summary>
public interface IMeerkatNotes
{
    /// <summary>
    /// The entries of plugins in the menu of a note, the one behind a right click on it in the list.
    /// <see cref="Contribution{TContext}.AppliesTo"/> is asked when the menu opens, so it sees the
    /// note the user pointed at; <see cref="Contribution{TContext}.Run"/> only once they chose the entry.
    /// </summary>
    IContributions<NoteContext> NoteMenu { get; }

    /// <summary>
    /// The entries offered for a note, in the order they were added. For the Notes widget, which lists
    /// them in the menu. Call it on the UI thread.
    /// </summary>
    IReadOnlyList<NoteMenuEntry> NoteMenuFor(NoteContext note);
}

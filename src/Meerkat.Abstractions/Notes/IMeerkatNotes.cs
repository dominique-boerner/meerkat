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

/// <summary>How writing a note went: the note that was written, or why there is none.</summary>
/// <param name="Note">The note as it is after writing; null when nothing was written.</param>
/// <param name="Error">Why nothing was written, in words for the user; null when it worked.</param>
public sealed record NoteWriteResult(NoteContext? Note, string? Error)
{
    /// <summary>True if the note was written.</summary>
    public bool Succeeded => Note is not null;

    /// <summary>The result for a note that was written.</summary>
    public static NoteWriteResult Written(NoteContext note)
    {
        ArgumentNullException.ThrowIfNull(note);
        return new NoteWriteResult(note, null);
    }

    /// <summary>The result for a note that was not written, with the reason for the user.</summary>
    public static NoteWriteResult Failed(string error) => new(null, error);
}

/// <summary>
/// Whoever writes notes for plugins. The Notes widget is, while it runs: it knows the folder of the
/// notes, which names are free and how the scratchpad is laid out. A plugin does not implement this;
/// it asks <see cref="IMeerkatNotes"/>.
/// </summary>
public interface INoteWriter
{
    /// <summary>See <see cref="IMeerkatNotes.AddQuickNote"/>.</summary>
    NoteWriteResult AddQuickNote(string text);

    /// <summary>See <see cref="IMeerkatNotes.CreateNote"/>.</summary>
    NoteWriteResult CreateNote(string title, string markdown, string folder);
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

    // What follows came with the contracts 2.2. Each has a body so that what implemented this interface
    // before, such as a stand-in in the tests of a plugin, still builds; that one writes nothing.

    /// <summary>
    /// True while notes can be written for a plugin, which is while the Notes widget runs. Ask before
    /// offering the user something that ends in a note.
    /// </summary>
    bool CanWrite => false;

    /// <summary>
    /// Adds a line to the quick notes of the scratchpad, stamped with the time, as the hotkey of the
    /// Notes widget does. The note of the result is the scratchpad. Call it on the UI thread.
    /// </summary>
    NoteWriteResult AddQuickNote(string text) => NoteWriteResult.Failed(NotOffered);

    /// <summary>
    /// Creates a note with this title and text. It never replaces a note: where the title is taken, the
    /// note gets another one, which the result names. Call it on the UI thread.
    /// </summary>
    /// <param name="title">The title, which becomes the name of the file. What a file name cannot hold is left out.</param>
    /// <param name="markdown">The text of the note.</param>
    /// <param name="folder">The folders to put it in, with "/" between them; they are created if they are missing. Empty for the top level.</param>
    NoteWriteResult CreateNote(string title, string markdown, string folder = "") => NoteWriteResult.Failed(NotOffered);

    /// <summary>
    /// For the Notes widget: says who writes the notes plugins ask for. Dispose what is returned when
    /// the widget stops. The one who offered last writes.
    /// </summary>
    IDisposable Provide(INoteWriter writer) => throw new NotSupportedException(NotOffered);

    private const string NotOffered = "This IMeerkatNotes does not write notes, which came with the contracts 2.2.";

    // What follows came with the contracts 2.5, with a body each for the same reason.

    /// <summary>
    /// True while the notes can be listed and searched for a plugin, which is while the Notes widget
    /// runs. As with reports, there is nothing the user has to allow first: say in your own settings
    /// what you read of the notes and where it goes, and leave it to the user whether you do.
    /// </summary>
    bool CanRead => false;

    /// <summary>
    /// The notes of all folders, the ones changed last first, without their text: the scratchpad is
    /// among them, the archive of the scratchpad is not. The text of a note is in its file,
    /// <see cref="NoteContext.FilePath"/>, as it was last saved. Empty while <see cref="CanRead"/> is
    /// false. Call it on the UI thread.
    /// </summary>
    IReadOnlyList<NoteSummary> ListNotes() => [];

    /// <summary>
    /// The notes whose text holds the given text, whatever its case, as the search of the Notes widget
    /// finds them: each with the first line that holds it. Empty for an empty text and while
    /// <see cref="CanRead"/> is false. Call it on the UI thread.
    /// </summary>
    IReadOnlyList<NoteMatch> SearchNotes(string text) => [];

    /// <summary>
    /// For the Notes widget: says who lists and searches the notes for plugins. Dispose what is
    /// returned when the widget stops. The one who offered last is asked.
    /// </summary>
    IDisposable Provide(INoteReader reader) => throw new NotSupportedException("This IMeerkatNotes does not read notes, which came with the contracts 2.5.");
}

/// <summary>A note as a list names it: which one it is and when it last changed, without its text.</summary>
/// <param name="Note">The note, with the file its text is in.</param>
/// <param name="LastModified">When the file was last written.</param>
public sealed record NoteSummary(NoteContext Note, DateTimeOffset LastModified);

/// <summary>A note a search found.</summary>
/// <param name="Note">The note, with the file its text is in.</param>
/// <param name="Snippet">The first line of the note that holds what was searched for, cut to a length that fits a list.</param>
public sealed record NoteMatch(NoteContext Note, string Snippet);

/// <summary>
/// Whoever lists and searches the notes for plugins. The Notes widget does, while it runs: it knows
/// the folder of the notes and which files in it are notes. A plugin does not implement this; it
/// asks <see cref="IMeerkatNotes"/>.
/// </summary>
public interface INoteReader
{
    /// <summary>See <see cref="IMeerkatNotes.ListNotes"/>.</summary>
    IReadOnlyList<NoteSummary> ListNotes();

    /// <summary>See <see cref="IMeerkatNotes.SearchNotes"/>.</summary>
    IReadOnlyList<NoteMatch> SearchNotes(string text);
}

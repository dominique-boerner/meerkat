# Extending Meerkat

A plugin does not have to bring a widget. It can add to what Meerkat and its widgets already show, and everything it adds goes through one object, `IMeerkatApp`.

A plugin does not have to bring a widget. It can also add to what Meerkat and its widgets already
show: an action on a failed pipeline, for example, that the Git widget lists in the menu of the
pipeline. Such a plugin is an **extension**. A plugin may hold widgets, extensions or both.

Everything a plugin adds goes through one object, `IMeerkatApp`:

- A plugin without a widget implements `IMeerkatPlugin` in a public class. Meerkat creates it once
  at its start and calls `Load` with the app. The constructor may ask for the
  [services of the shell](services.md).
- A widget asks for `IMeerkatApp` in its constructor, like for any other service.

```csharp
public sealed class LogHintsPlugin : IMeerkatPlugin
{
    public void Load(IMeerkatApp app) => app.Reports.Actions.Add(new Contribution<WidgetReportContext>
    {
        Id = "hints",
        Label = "Why?",
        AppliesTo = context => context.Report.Kind == "pipeline-failed",
        Run = async (context, cancellationToken) =>
        {
            var text = await context.Report.Read(cancellationToken);
            var lines = FindWhatStandsOut(text);
            return lines.Count == 0
                ? WidgetActionResult.Success("No line stands out.")
                : WidgetActionResult.Success(lines[0], string.Join(Environment.NewLine, lines));
        },
    });
}
```

- **Every addition has the same shape**, a `Contribution<TContext>`: an id, a label, optionally
  `AppliesTo`, and `Run`, which returns a `WidgetActionResult`. What differs from place to place is
  the context, which says what the user started it on. Today there are two such places, the
  [actions on reports](reports.md#actions-on-reports) and the [menu of a note](#the-menu-of-a-note). The
  [actions for a machine](actions.md#actions-for-a-machine) are added the same way and have the same four
  members, and more of their own, as such an action can ask first and have something chosen.
- **What is added belongs to the plugin.** Meerkat names the plugin where the addition shows and in
  the settings, under *Plugins*. Adding the same id again replaces the earlier one. `Add` returns
  something to dispose, for a widget that takes its additions back when it stops; a plugin that
  never does can ignore it.
- **`Load` only adds.** It runs on the UI thread before the widgets start; what takes time belongs
  into `Run`. An exception in `Load` is shown for the plugin in the settings and affects nothing
  else.
- **A plugin never puts a view into the page of another widget.** It hands back a result, and the
  widget the user clicked in shows it.

## The menu of a note

The widgets that come with Meerkat belong to the product, and a plugin can add to them where they
open a place for it. The Notes widget opens the menu of a note, the one behind a right click on it
in the list:

```csharp
app.Notes.NoteMenu.Add(new Contribution<NoteContext>
{
    Id = "word-count",
    Label = "Count words",
    Run = async (note, cancellationToken) =>
    {
        var text = await File.ReadAllTextAsync(note.FilePath, cancellationToken);
        return WidgetActionResult.Success($"{text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length} words");
    },
});
```

- A `NoteContext` holds the title of the note, the folders it is in, and the full path of its file.
  Notes are Markdown files: read and change the file, and the widget notices the change on its own.
  What the user was typing is written before `Run` is called.
- The entries of plugins stand in a part of their own in the menu, above the one that deletes, with
  the plugin as their tooltip. The scratchpad gets them too.
- `AppliesTo` is asked when the menu opens, so it sees which note the user pointed at; `Run` only
  once they chose the entry. Nothing else of the notes is handed to a plugin.
- The message of the result is shown at the top right of the page, where it otherwise says that the note was saved; a
  failure is shown there with its detail. Return `WidgetActionResult.Done` to say nothing.
- These types are in the namespace `Meerkat.Abstractions.Notes`.

## Writing notes

A plugin can also write notes, without knowing where they are kept. It needs the contracts 2.2:

```csharp
if (app.Notes.CanWrite)
{
    // A line in the quick notes of the scratchpad, stamped with the time, as Ctrl+Alt+N writes it.
    app.Notes.AddQuickNote("the test token expires on Friday");

    // A note of its own, here in the folder "Builds".
    var written = app.Notes.CreateNote("Nightly of 6 December", "## What failed\n\n- …", "Builds");
    if (!written.Succeeded)
    {
        return WidgetActionResult.Failure("The note was not written", written.Error);
    }
}
```

- `CanWrite` is true while the Notes widget runs. Without it both calls return a result that says
  so, and nothing throws.
- `CreateNote` never replaces a note. Where the title is taken, the note gets another one; the
  `NoteContext` of the result names the title, the folder and the file it ended up with. Folders are
  named with `/` between them and are created if they are missing.
- Both are called on the UI thread and return when the note is written. What went wrong is in
  `Error`, in words for the user.
- Write only what the user asked for, and tell them where it went: Meerkat does not mark a note as
  written by a plugin.

## Reading notes

A plugin can list and search the notes, for something that answers from them. It needs the
contracts 2.5:

```csharp
if (app.Notes.CanRead)
{
    // Every note with its folder, its file and when it last changed, the newest first.
    foreach (var listed in app.Notes.ListNotes())
    {
        // listed.Note.Title, listed.Note.Folder, listed.Note.FilePath, listed.LastModified
    }

    // The notes whose text holds this, each with the first line that does.
    foreach (var found in app.Notes.SearchNotes("release"))
    {
        var text = await File.ReadAllTextAsync(found.Note.FilePath, cancellationToken);
    }
}
```

- `CanRead` is true while the Notes widget runs. Without it both lists are empty, and nothing throws.
- A list names the notes without their text. The text is in the file of the note, as it was last
  saved; read only the notes you need.
- The scratchpad is among the notes, the archive of the scratchpad is not.
- `SearchNotes` finds what the search of the Notes widget finds: the text as it is typed, in
  whatever case.
- There is nothing the user has to allow first: whoever installed a plugin gave it their rights.
  So leave it to the user whether you read their notes, with a setting of your own that says what
  is read and where it goes, above all if it leaves the computer, and say afterwards which notes
  you read.

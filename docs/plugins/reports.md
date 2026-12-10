# Reports

A report is what a widget lets plugins read, as text. Plugins offer actions on reports, and the widget shows those actions where the report is.

A widget can let plugins read what it knows. A widget that watches pipelines offers the ones that
failed with the end of their logs this way; a plugin that explains failures, writes a summary or
posts to a chat reads them and offers actions on them, and neither has to know the other.

## Offering reports

Say what the widget shares, and list what there is to read right now:

```csharp
public string? ReportsDescription => "The free space of the drives it watches.";

public IReadOnlyList<WidgetReport> Reports =>
[
    new()
    {
        Id = "drive:C",
        Kind = "drive-low",
        Title = "The home directory is almost full",
        Severity = WidgetSeverity.Warning,
        Since = _lowSince,
        Read = async cancellationToken => $"C: has {await MeasureAsync(cancellationToken):0.0} GB free of 512 GB.",
    },
];
```

- **What you list is what plugins may read.** There is nothing the user has to allow first: whoever
  installed a plugin gave it their rights already. So list only what is meant to be read, and leave
  out what must not leave the widget. Without a `ReportsDescription` a widget shares nothing,
  whatever it lists.
- `Kind` says what sort of thing a report is about, as a word you choose and document, such as
  `pipeline-failed`. Whoever offers an action decides by it whether the action fits. There is no
  list of kinds; prefix what is not obvious with something of your own, as with the id of a widget.
- `Reports` is read on the UI thread, and often: keep the getter cheap, like `Actions`. What takes
  time, such as fetching a log, belongs into `Read`, which is only called when somebody wants the
  text.
- A report is plain text, written to be read without the widget's page next to it: say what it is
  about before the details. Offer one report per thing that is wrong, with its severity and since
  when, and where it helps one with `WidgetSeverity.Ok` that describes how things stand otherwise.
- Keep the `Id` stable while a report is about the same thing; readers use it to tell what is new,
  and what an action said stays with the report by it.
- Leave out what must not leave the widget. Whoever reads a report may pass it on, to a file or to a
  service on the internet, so remove tokens and passwords from logs before handing them out.

### Sections

A report that is made of parts a reader may not want all of, such as the stages of a pipeline and
the end of its logs, names them as `Sections`. This needs the contracts 2.5.

```csharp
var sections = new WidgetReportSection[]
{
    new() { Id = "summary", Title = "Which drive, and how full it is", Read = _ => Task.FromResult(Describe()) },
    new() { Id = "largest", Title = "The largest folders on it", Read = MeasureFoldersAsync },
};

new WidgetReport
{
    // …
    Sections = sections,
    Read = cancellationToken => WidgetReport.ReadSectionsAsync(sections, cancellationToken),
};
```

- `Read` still returns all of the report, so a reader that knows nothing of sections loses nothing.
  `WidgetReport.ReadSectionsAsync` puts sections together, with an empty line between them.
- The `Id` of a section stays the same for every report of a kind, and belongs to what you document
  about that kind: a reader lets its user choose among the sections before there is such a report.
  The `Title` says what the section holds, in words a user can choose by.
- A section returns an empty text when it has nothing to say about this report; it is left out then.
- Sections of one report often need the same request. Make it once and share the answer between
  them, as a reader may ask for each of them.

## Reading reports

`app.Reports` reads what the widgets share:

```csharp
foreach (var source in app.Reports.All())
{
    // source.WidgetId, source.WidgetTitle, source.Description, source.IsShared
    foreach (var report in source.Reports.Where(report => report.Severity == WidgetSeverity.Error))
    {
        var text = await report.Read(cancellationToken);
    }
}
```

- `All()` returns the running widgets that have something to share. One that is switched off or
  suspended is not among them. `IsShared` is always true; it is left from a switch Meerkat had up to
  2.1.
- Call `All()` on the UI thread. `Changed` is raised there when a widget started or stopped
  or offers something else, and when an action was added, started or finished. Do not answer it by
  raising `StatusChanged` unless your status did change.
- `Read` may take a while and may throw; a report you cannot read must not take yours down.
- A report with `Sections` can be read in part: hand the ones you want to
  `WidgetReport.ReadSectionsAsync`, chosen by their `Id`, which the widget documents. Read a section
  you do not know rather than leaving it out, so that what a widget adds later is not lost.
- Say in your own settings or on your page where what you read goes, above all if it leaves the
  computer.

## Actions on reports

A plugin adds an action with `app.Reports.Actions.Add`, as in the example
[above](extending.md). The widget the report belongs to offers it: the Git widget lists it in
the menu of the run, under the name of the plugin, and shows the answer below the run.

- An action is handed the report the user chose it on. `AppliesTo` is
  called whenever the actions are listed, so keep it cheap; without it the action is offered for
  every report.
- `Run` gets the report of the moment the user clicked, and may take as long as it needs; the
  widget shows that it is at work. A second click meanwhile waits for the same answer.
- Return what there is to say. `Message` is the line that says most, `Detail` what goes with it and
  may be several lines, such as the lines of a log with their numbers. Only state what the report
  shows, and quote it word for word, so that it can be checked.
- Return a failure, or throw, when it did not work: the widget shows the message, so write it for
  the user.
- Say in the result what was read and where it went, above all if it left the computer.

## Showing actions

A widget that offers reports shows the actions others added to them. Ask for them by the id of the
report:

```csharp
app.Reports.Changed += (_, _) =>
{
    foreach (var row in Rows)
    {
        // Label, Owner, IsRunning, Result, Run, Dismiss
        row.Actions = app.Reports.ActionsFor(Id, row.ReportId);
    }
};

// Behind the button of an action:
await action.Run(cancellationToken);
```

- Show a button for every action, with its `Label`, in the order they come, and name the `Owner`
  as its tooltip: the user should see whose answer they get.
- `ActionsFor` is empty for a report that is not offered right now. A widget without reports has
  nothing to do here.
- Look the actions up again whenever `Changed` is raised, and after you rebuilt your rows. Meerkat
  keeps what an action said until the user puts it away or the report is gone, so `Result` outlasts
  a refresh of your list.
- Show `Result` below what the report is about: the message, the detail in the font
  `Overlay.MonoFont` if it has one, and whether it failed. Offer to put it away with `Dismiss`.
- `Run` never throws; an action that failed says so in its result. While `IsRunning`, show that
  instead of the button.

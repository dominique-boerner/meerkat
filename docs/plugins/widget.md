# The widget

A widget is a class that implements `IOverlayWidget` from `Meerkat.Abstractions`. This page goes through the interface, and through what the shell does with what a widget reports.

## What a widget gives the shell

A widget is a class that implements `IOverlayWidget` from `Meerkat.Abstractions`. It contributes two
things to the shell:

- a **status** and **alerts** for the status bar, which is all the user sees while everything works
- a **page** in the panel, where the user looks at details and acts on them

The shell draws the status bar and the panel, decides what is prominent enough to show, and isolates
failures.

## The interface

This widget watches the free space of the home directory. It reports a status for the status bar, raises an alert
when space runs low, and shows a line of text as its page.

```csharp
using System.IO;
using Avalonia.Controls;
using Avalonia.Threading;
using Meerkat.Abstractions;

public sealed class DiskWidget(IOverlayState overlayState) : IOverlayWidget
{
    private const double WarningThresholdGigabytes = 20;

    private DispatcherTimer? _timer;
    private TextBlock? _view;
    private DateTimeOffset? _lowSince;

    public event EventHandler? StatusChanged;

    public string Id => "disk";

    public string Title => "Disk";

    public string Icon => "";

    public Control View => _view ??= new TextBlock();

    public WidgetStatus? Status { get; private set; }

    public IReadOnlyList<WidgetAlert> Alerts { get; private set; } = [];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Made here: the timer belongs to the UI thread, which starts the widget.
        _timer ??= new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, OnTick);
        _timer.Start();
        Refresh();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Stop();
        return Task.CompletedTask;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // Skip work nobody can see.
        if (overlayState.IsVisible)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var freeGigabytes = new DriveInfo(home).AvailableFreeSpace / 1e9;
        var isLow = freeGigabytes < WarningThresholdGigabytes;
        _lowSince = isLow ? _lowSince ?? DateTimeOffset.Now : null;

        Status = new WidgetStatus("Disk", $"{freeGigabytes:0} GB", isLow ? WidgetSeverity.Warning : WidgetSeverity.Ok);
        Alerts = isLow
            ? [new WidgetAlert(WidgetSeverity.Warning, "The home directory is almost full", $"{freeGigabytes:0} GB free", _lowSince!.Value)]
            : [];
        if (_view is not null)
        {
            _view.Text = $"{freeGigabytes:0.0} GB free";
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
```

| Member | Purpose |
|---|---|
| `Id` | Stable identifier. Used as the key for the stored settings, so do not change it after release. |
| `Title` | Shown in the settings, and on the tab of the widget in the panel. A widget that reports a `Status` has its chips of the status bar as its tab instead. |
| `Icon` | A glyph of the icon font of the theme, by its code point in Segoe Fluent Icons; shown on the cards of the widget, in the action search and in the settings. See [Icons](styling.md#icons). |
| `View` | The widget's page in the panel. Created lazily on the UI thread; return the same instance on every call. |
| `HeaderView` | Optional content above the page, for example a summary and buttons. |
| `Status` | The widget's chip in the status bar: a label, a compact figure and a severity. Return null while there is nothing to report. |
| `AdditionalStatuses` | Further chips, shown right after `Status`. For the rare widget that watches two things worth telling apart at a glance, as the Docker widget does with containers and images. |
| `Alerts` | Conditions that need attention right now. An alert may bring an `Icon` that tells what it is about; otherwise its card shows the icon of the widget. Keep the title stable while the alert says the same thing: a card the user put away returns when the title changes. An action whose targets are not found by their title alone, such as notes by their text, finds further ones for what the user typed in `FindTargets`. An alert may also name one of the `Actions` of the widget in its `Action`, with the word for the button and, where the action asks for one, the target; its card then offers to run it, the way the action search would. |
| `MinimumPanelWidth` | How wide the panel needs to be while the page of the widget is shown, in device-independent pixels, such as for a page with a wide table. Null (the default) asks for nothing. The panel is as wide as the user set it or as the page needs, whichever is more, follows the tab that is shown and stays within the screen. The width is read when the tab is chosen and when the panel is placed, so a page that changes while it is shown (a list, then a detail view) cannot ask for another width in between. While such a page is shown, dragging the corner of the panel changes the width the user set only once it is dragged beyond what the page needs. Contracts 2.4. |
| `PrefersFullScreen` | True for a page that is best seen with the panel filling the screen, such as a board or a page that is worked in rather than glanced at. False (the default) gives the page the size the user chose. While the page is shown the panel then takes the whole working area of the monitor, so the taskbar stays free; its tabs and its head stay, and another tab gets the size the user chose again. It is only the default: the user switches it on or off for each widget in the settings, on the page of the widget under *In the panel*. Read when the tab is chosen, when the panel is placed and when the settings open. Contracts 2.7. |
| `StatusCard` | Optional card below the status bar for something the user chose to keep in view, see [Status cards and hotkeys](#status-cards-and-hotkeys). |
| `Hotkeys` | Optional global hotkeys, see [Status cards and hotkeys](#status-cards-and-hotkeys). |
| `Actions` | Optional things the widget does on request, see [Actions](actions.md#actions-of-a-widget). |
| `GetMachineActions` | Obsolete: add a `MachineAction` through `IMeerkatApp` instead, see [Actions for a machine](actions.md#actions-for-a-machine). |
| `ReportsDescription`, `Reports` | Optional: what the widget lets plugins read and act on, see [Reports](reports.md). |
| `StatusChanged` | Raise it whenever `Status`, `AdditionalStatuses`, `Alerts`, `StatusCard` or what `GetMachineActions` answers changed. It may be raised from any thread. |
| `Settings` | Optional: what can be set about the widget, as options Meerkat draws the page from, see [Settings](settings.md). |
| `SettingsPage` | Optional settings page the widget draws all by itself; not asked for where `Settings` is there. |
| `StartAsync` / `StopAsync` | Called when the widget is enabled, disabled or restarted, and on shutdown. Both run on the UI thread. |

## Status and alerts

The status bar is always visible, so the shell is strict about what reaches it:

| Severity | Status bar | Panel |
|---|---|---|
| `Ok` | Green chip | No badge |
| `Warning` | Yellow chip; the alert is only counted ("+2 more hints"), unless it is marked `Prominent`, which gives it a yellow card | Yellow badge on the widget's tab |
| `Error` | Red chip and a card with title, detail and age | Red badge on the widget's tab |

Choose severities with that in mind:

- Use `Error` for things that are broken and that the user would want to know about immediately, such
  as a failed pipeline or an unreachable service.
- Use `Warning` for things worth knowing that can wait, such as a review request.
- Mark a warning as `Prominent` only if it explains trouble the user is about to run into elsewhere,
  such as a disturbance of a service they depend on. It then gets a card like an error does.
- Do not raise an alert for a state the user chose, such as a container they stopped, or for a widget
  that is simply not set up yet. Return a null `Status` in the latter case.
- Set `Since` to the moment the condition was first observed and keep it stable across refreshes; the
  shell shows it as the alert's age and uses it to order cards.
- Show the same problem on your page, with the actions to resolve it. A click on the card only opens
  your page; it cannot act on the problem.

## Status cards and hotkeys

A widget can keep something in view below the status bar by returning a `WidgetStatusCard`: a title
and a few lines, each optionally struck through. Only do this on the user's request, for example
behind a pin button, and return null otherwise. A click on the card opens your page, so a card can be
read but not operated.

A widget can also offer global hotkeys:

```csharp
public IReadOnlyList<WidgetHotkey> Hotkeys =>
[
    new("quick-note", "Quick note", "Ctrl+Alt+N", ShowCaptureWindow),
];
```

The shell registers them while the widget is enabled, lists them on the *General* page of the
settings so the user can change the combination, and calls the handler on the UI thread. The id
identifies the hotkey in the stored settings, so keep it stable. A hotkey should do something that is
worth interrupting the user's work for, such as opening a window of your own for a quick entry.

## Behaving well

- **Keep reporting while the panel is closed.** The status bar depends on it. Only stop polling while
  `IOverlayState.IsVisible` is `false`, which means the user has hidden Meerkat.
- **Keep the UI thread free.** `StartAsync`, `StopAsync` and all view code run on the UI thread;
  move I/O and process calls to background work and return quickly.
- **Stop cleanly.** `StopAsync` should cancel background work and release resources. The shell stops
  waiting after a few seconds.
- **Fail loudly.** If `View` or `StartAsync` throws, the shell suspends the widget, logs the
  exception, reports it in the status bar and offers a restart. Prefer that over swallowing errors
  you cannot handle.

## Reference implementations

`samples/Meerkat.Plugins.Sample` is the smallest plugin there is, and
`samples/Meerkat.Plugins.LogHints` one without a widget: it [extends Meerkat](extending.md)
with an action on what widgets report, which answers with the lines that stand out.

`src/Meerkat.Widgets.Docker` is a complete widget that uses most of what is described here: status
and alerts, a header view, a settings page, an embedded log viewer, polling that pauses while hidden,
and view models covered by unit tests.

`src/Meerkat.Widgets.Git` shows how to talk to a web API: two providers behind one interface, a token
kept in the secret store, error states for expired tokens and rate limits, and tests that replace the
HTTP layer with canned responses. It also offers [reports](reports.md), one per run that failed with
the end of its log, and [shows the actions](reports.md#showing-actions) of plugins on the rows of those runs.

`src/Meerkat.Widgets.Server` monitors several independent targets: one polling loop per host with its
own interval, alerts that keep the time a problem started, a list that sorts itself by severity, and
a settings page with a list and an edit form.

`src/Meerkat.Widgets.Services` polls web addresses that belong to others: one request per check with
a floor for the interval, a failed check that is kept apart from a bad state, prominent warnings,
and a settings form with a test request.

`src/Meerkat.Widgets.Notes` works without any polling: it keeps its data in files, watches them for
changes made elsewhere, offers global hotkeys with a window of its own, and pins a card below the
status bar.

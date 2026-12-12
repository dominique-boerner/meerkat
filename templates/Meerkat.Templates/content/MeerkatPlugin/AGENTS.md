# Notes for coding assistants

This project is a plugin for [Meerkat](https://github.com/dominique-boerner/meerkat), a desktop
overlay for developers on Windows, Linux and macOS. Meerkat loads the assembly from its plugins folder; every public
class in it that implements `IOverlayWidget` becomes a widget.

The contracts come from the package `DominiqueBoerner.Meerkat.Abstractions` (namespace
`Meerkat.Abstractions`). Read its types instead of guessing them, and
[the documentation for plugins](https://dominique-boerner.github.io/meerkat/docs/plugins/)
for how they are meant to be used.

## Commands

- `dotnet build` builds the plugin.
- `dotnet build -t:InstallPlugin` also copies it into the plugins folder, `%LocalAppData%\Meerkat\plugins`
  on Linux `~/.local/share/Meerkat/plugins`, on macOS `~/Library/Application Support/Meerkat/plugins`. It fails while Meerkat runs, as a loaded plugin keeps its files open. Do not end Meerkat yourself; ask.

## What the plugin declares

`Acme.Plugin.xml` names under `<Capabilities>` what the plugin can do, each with a sentence on what it
uses it for. Meerkat reads the same from the code and marks what is found and not declared. When a
change makes the plugin start programs, use the network, files or the registry, call native code,
load code, or ask Meerkat for accounts, secrets, machines, notes or reports, add the `<Capability>`
for it in the same change, and remove one the plugin no longer needs. The ids and what tells each are in
[Saying what your plugin can do](https://dominique-boerner.github.io/meerkat/docs/plugins/publishing/#saying-what-your-plugin-can-do).

## What a widget consists of

- `Status` is its entry in the status bar, `Alerts` what needs attention, `View` its page in the
  panel. Raise `StatusChanged` whenever `Status`, `AdditionalStatuses`, `Alerts` or `StatusCard`
  changed.
- Optional: `HeaderView`, `Settings`, `StatusCard`, `Hotkeys`, and `Actions` for the action
  search. All have defaults, so only implement what the widget uses.
- The constructor may ask for `IOverlayState`, `IWidgetSettingsStore`, `IWidgetSecretStore`,
  `IOverlayCommands` and `IMeerkatApp`. With the package `DominiqueBoerner.Meerkat.Ssh` also for
  `ISshClient` and `MachineRegistry`.
- `IMeerkatApp.Machines.Actions` adds things the plugin does for one of those machines, shown by the
  Server widget with the machine. Keep `AppliesTo` cheap: it is asked once per machine and often. Do
  not use `GetMachineActions` of the widget for it, which is obsolete. It needs the contracts 2.1.
- `ReportsDescription` and `Reports` let plugins read what this widget knows, as text, once the
  user allowed it. `IMeerkatApp.Reports` reads the reports of others and adds actions to them,
  which the widget a report belongs to shows as buttons on its own page.
- `IMeerkatApp.Notes.NoteMenu` adds an entry to the menu of a note in the Notes widget; it gets the
  title, the folders and the file of the note the user chose it on.
- `IMeerkatApp.Notes.AddQuickNote` and `CreateNote` write a line to the scratchpad or a new note,
  while `CanWrite` is true. They need the contracts 2.2.
- `IMeerkatApp.Notes.ListNotes` and `SearchNotes` name the notes of the user, without their text,
  while `CanRead` is true; the text is in the file of a note. Read notes only where the user set
  the plugin to, and say which ones were read. They need the contracts 2.5.
- For something to press in the settings, such as "Test connection" or a link to the page a token is
  made on, describe a `WidgetActionOption` instead of drawing a button; for a list the user types,
  such as ports to watch, a `WidgetListOption`. Both need the contracts 2.5.
- For a token, a password or a key file, do not add a field of your own: describe a `WidgetAccountOption` or show
  `AccountInput` with the `Kind` you need, keep the id of the account, and read its details with `IMeerkatApp.Accounts.Read`
  when a request is made. It needs the contracts 2.5.
- A plugin does not need a widget: a public class that implements `IMeerkatPlugin` gets the
  `IMeerkatApp` in `Load` and adds what the plugin contributes there.

## Rules

- `StartAsync`, `StopAsync` and all code of a view run on the UI thread. Move I/O, processes and
  the network to background work, and cancel it in `StopAsync`.
- Keep reporting while the panel is closed. Only stop polling while `IOverlayState.IsVisible` is
  `false`.
- Do not catch what cannot be handled: if `View` or `StartAsync` throws, Meerkat suspends the
  widget, says so and offers a restart.
- Do not change the `Id` of the widget, of an action or of a hotkey: what the user stored is kept
  under it.
- Secrets such as tokens go into `IWidgetSecretStore`, never into the settings.
- `Error` is for what is broken and cannot wait, `Warning` for what can. No alert for a state the
  user chose or for a widget that is not set up yet; return a null `Status` then.
- Reach colors, fonts and styles of the theme with `DynamicResource` and keys such as
  `Overlay.Text`, `Overlay.TextMuted`, `Overlay.MonoFont`, `Overlay.Button` and `Overlay.Hint`. Do
  not set a background on the page.
- Never put a view of this plugin into the page of another widget. To add to what another widget
  shows, add an action to its reports and return a `WidgetActionResult`; that widget shows it.
  Leave tokens and passwords out of reports, and say in the result of an action what was read and
  where it was sent.
- Keep `ExcludeAssets="runtime"` on the references to the contracts: Meerkat brings them itself.
- Raise the version of the contracts in the project file only when the plugin needs what was
  added: a Meerkat that brings an older contract refuses the plugin.

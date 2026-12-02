# Notes for coding assistants

This project is a plugin for [Meerkat](https://github.com/dominique-boerner/meerkat), a desktop
overlay for developers on Windows. Meerkat loads the assembly from its plugins folder; every public
class in it that implements `IOverlayWidget` becomes a widget.

The contracts come from the package `DominiqueBoerner.Meerkat.Abstractions` (namespace
`Meerkat.Abstractions`). Read its types instead of guessing them, and
[Building widgets](https://github.com/dominique-boerner/meerkat/blob/main/docs/building-widgets.md)
for how they are meant to be used.

## Commands

- `dotnet build` builds the plugin.
- `dotnet build -t:InstallPlugin` also copies it into `%LocalAppData%\Meerkat\plugins`. It fails
  while Meerkat runs, as a loaded plugin keeps its files open. Do not end Meerkat yourself; ask.

## What a widget consists of

- `Status` is its entry in the status bar, `Alerts` what needs attention, `View` its page in the
  panel. Raise `StatusChanged` whenever `Status`, `AdditionalStatuses`, `Alerts` or `StatusCard`
  changed.
- Optional: `HeaderView`, `SettingsPage`, `StatusCard`, `Hotkeys`, and `Actions` for the action
  search. All have defaults, so only implement what the widget uses.
- The constructor may ask for `IOverlayState`, `IWidgetSettingsStore`, `IWidgetSecretStore`,
  `IOverlayCommands`, `IWidgetReports` and `IWidgetFindings`. With the package
  `DominiqueBoerner.Meerkat.Ssh` also for `ISshClient` and `MachineRegistry`.
- `ReportsDescription` and `Reports` let other widgets read what this one knows, as text, once the
  user allowed it. `IWidgetReports` reads the reports of others, and `IWidgetFindings` attaches a
  `WidgetFinding` to one of them, which the widget it belongs to shows on its own page.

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
  shows, attach a finding to its report; it is shown with the template `Overlay.Finding` of the
  theme. Leave tokens and passwords out of reports, and say in the `Note` of a finding what was
  read and where it was sent.
- Keep `ExcludeAssets="runtime"` on the references to the contracts: Meerkat brings them itself.
- Raise the version of the contracts in the project file only when the plugin needs what was
  added: a Meerkat that brings an older contract refuses the plugin.

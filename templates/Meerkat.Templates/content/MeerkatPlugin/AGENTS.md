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
- The constructor may ask for `IOverlayState`, `IWidgetSettingsStore`, `IWidgetSecretStore` and
  `IOverlayCommands`. With the package `DominiqueBoerner.Meerkat.Ssh` also for `ISshClient` and
  `MachineRegistry`.
- `GetMachineActions` offers things for one of those machines, shown by the Server widget with the
  machine (contracts 1.6 or later). Keep it cheap: it is asked once per machine and often.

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
- Keep `ExcludeAssets="runtime"` on the references to the contracts: Meerkat brings them itself.
- Raise the version of the contracts in the project file only when the plugin needs what was
  added: a Meerkat that brings an older contract refuses the plugin.

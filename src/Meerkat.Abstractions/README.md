# DominiqueBoerner.Meerkat.Abstractions

The contracts a widget for [Meerkat](https://github.com/dominique-boerner/meerkat) implements, and
the theme of its shell. Meerkat is a desktop overlay for developers, built from widgets with Avalonia;
with this package you build a widget of your own as a plugin, without the source of Meerkat.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <!-- Meerkat brings the contracts itself, so they are built against but not copied. -->
    <PackageReference Include="DominiqueBoerner.Meerkat.Abstractions" Version="2.6.0" ExcludeAssets="runtime" />
  </ItemGroup>
</Project>
```

Every public class that implements `IOverlayWidget` becomes a widget. Build the project and copy its
output into a folder of the same name as the assembly below `%LocalAppData%\Meerkat\plugins`, on
Linux below `~/.local/share/Meerkat/plugins`, on macOS below
`~/Library/Application Support/Meerkat/plugins`.

The template `DominiqueBoerner.Meerkat.Templates` creates such a project with a first widget:
`dotnet new install DominiqueBoerner.Meerkat.Templates`, then `dotnet new meerkat-plugin -n Acme.Deploys`.

[The documentation for plugins](https://dominique-boerner.github.io/meerkat/docs/plugins/)
describes the interface, the services of the shell and the theme.

## What is in it

| Type | What it is for |
|---|---|
| `IOverlayWidget` | The widget: its page, its entry in the status bar, alerts, actions, hotkeys |
| `IOverlayState`, `IOverlayCommands` | Whether Meerkat is visible, and asking the shell to open something |
| `IWidgetSettingsStore`, `IWidgetSecretStore` | Settings in the settings file, secrets in the keyring of the system |
| `IWidgetSettings`, `WidgetOption` | What can be set about a widget, for Meerkat to draw the page: `WidgetToggleOption`, `WidgetChoiceOption`, `WidgetTextOption`, `WidgetAccountOption`, `WidgetActionOption` (a button with its result, or a link) and `WidgetListOption` (a list the user edits by typing) |
| `IMeerkatApp`, `IMeerkatPlugin` | The places where a plugin adds to what Meerkat and its widgets show, and the entry of a plugin without a widget |
| `Contribution<TContext>` | The shape of everything a plugin adds: a label, and what to do once the user asked for it |
| `Notes.IMeerkatNotes`, `Notes.NoteContext` | The menu of a note in the Notes widget, for a plugin to add entries to, writing a quick note or a new note, and listing and searching the notes |
| `WidgetReport`, `IMeerkatReports` | What a widget lets plugins read, and the actions plugins offer on it |
| `MachineAction`, `IMeerkatMachines` | What a plugin does for one of the shared machines, offered where the machine is shown |
| `Accounts.IMeerkatAccounts`, `Accounts.AccountInput`, `WidgetAccountOption` | The accounts the user entered once, and the field a widget shows to have one chosen in place of asking for a token |
| `WidgetMachineAction`, `IWidgetMachineActions` | The same as the contracts 2.0 had it, offered by a widget only; obsolete, and still working |
| `Settings.SettingRow` | One row of a page of settings, for a section a widget draws itself: a title, a hint, and at the right the control that sets it |
| `IPowerStatus` | Whether the computer runs on battery |
| `Themes/OverlayTheme.axaml` | Colors, fonts and control themes of the shell for Avalonia, reached with keys such as `Overlay.Text`, and the icon font they name |

## Versions

The package carries the version of the contract, not of Meerkat. Meerkat loads a plugin built
against the same major version and a minor version up to its own.

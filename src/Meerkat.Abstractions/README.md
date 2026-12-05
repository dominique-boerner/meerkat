# DominiqueBoerner.Meerkat.Abstractions

The contracts a widget for [Meerkat](https://github.com/dominique-boerner/meerkat) implements, and
the theme of its shell. Meerkat is a desktop overlay for developers on Windows, built from widgets;
with this package you build a widget of your own as a plugin, without the source of Meerkat.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <!-- Meerkat brings the contracts itself, so they are built against but not copied. -->
    <PackageReference Include="DominiqueBoerner.Meerkat.Abstractions" Version="1.5.0" ExcludeAssets="runtime" />
  </ItemGroup>
</Project>
```

Every public class that implements `IOverlayWidget` becomes a widget. Build the project and copy its
output into a folder of the same name as the assembly below `%LocalAppData%\Meerkat\plugins`.

The template `DominiqueBoerner.Meerkat.Templates` creates such a project with a first widget:
`dotnet new install DominiqueBoerner.Meerkat.Templates`, then `dotnet new meerkat-plugin -n Acme.Deploys`.

[Building widgets](https://github.com/dominique-boerner/meerkat/blob/main/docs/building-widgets.md)
describes the interface, the services of the shell and the theme.

## What is in it

| Type | What it is for |
|---|---|
| `IOverlayWidget` | The widget: its page, its entry in the status bar, alerts, actions, hotkeys |
| `IOverlayState`, `IOverlayCommands` | Whether Meerkat is visible, and asking the shell to open something |
| `IWidgetSettingsStore`, `IWidgetSecretStore` | Settings in the settings file, secrets in the Windows Credential Manager |
| `IMeerkatApp`, `IMeerkatPlugin` | The places where a plugin adds to what Meerkat and its widgets show, and the entry of a plugin without a widget |
| `Contribution<TContext>` | The shape of everything a plugin adds: a label, and what to do once the user asked for it |
| `Notes.IMeerkatNotes`, `Notes.NoteContext` | The menu of a note in the Notes widget, for a plugin to add entries to |
| `WidgetReport`, `IMeerkatReports` | What a widget lets plugins read once the user allowed it, and the actions plugins offer on it |
| `Themes/OverlayTheme.axaml` | Colors, fonts and styles of the shell, reached with keys such as `Overlay.Text` |

## Versions

The package carries the version of the contract, not of Meerkat. Meerkat loads a plugin built
against the same major version and a minor version up to its own.

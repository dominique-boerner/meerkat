# Moving a plugin to the contracts 2.0

With the contracts 2.0 a widget hands out controls of [Avalonia](https://avaloniaui.net/) instead of
WPF, so that one plugin runs wherever Meerkat does. A plugin built against 1.x is not loaded by a
Meerkat that brings 2.0; the *Plugins* page of the settings says that it has to be rebuilt. What a
widget reports, offers and stores did not change: only what it shows did.

What to do, in this order:

## 1. The project

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="DominiqueBoerner.Meerkat.Abstractions" Version="2.0.0" ExcludeAssets="runtime" />
  </ItemGroup>
</Project>
```

- `net10.0-windows` becomes `net10.0`, and `<UseWPF>true</UseWPF>` goes.
- The package of the contracts brings Avalonia along, in the version Meerkat uses. Do not reference
  Avalonia yourself in another version: Meerkat's is the one that gets loaded.
- `DominiqueBoerner.Meerkat.Ssh` goes to 2.0.0 as well.

## 2. The widget

| 1.x | 2.0 |
|---|---|
| `FrameworkElement View`, `FrameworkElement? HeaderView` | `Control View`, `Control? HeaderView` (`Avalonia.Controls`) |
| `FrameworkElement CreateView()` of `IWidgetSettingsPage` | `Control CreateView()` |
| `System.Windows.Threading.DispatcherTimer` | `Avalonia.Threading.DispatcherTimer`; create it in `StartAsync`, not with the widget |
| `Application.Current.Dispatcher.BeginInvoke(…)` | `Dispatcher.UIThread.Post(…)` |
| `SystemParameters.PowerLineStatus` | ask for `IPowerStatus` in the constructor |

Everything else of `IOverlayWidget` is as it was: `Status`, `Alerts`, `Actions`, `Hotkeys`,
`Reports`, `StatusChanged`, the services of the shell, the settings and the secrets a widget stored.
The id of the widget stays, and with it what the user set.

## 3. The views

A view is a file `*.axaml` with a code-behind `*.axaml.cs`:

```xml
<UserControl x:Class="Acme.Deploys.DeploysView"
             xmlns="https://github.com/avaloniaui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <TextBlock Text="LAST DEPLOY" Theme="{DynamicResource Overlay.ColumnHeader}" />
</UserControl>
```

- The theme has every key it had. What was a named style is a control theme:
  `Style="{DynamicResource Overlay.IconButton}"` becomes `Theme="{DynamicResource Overlay.IconButton}"`.
- `ToolTip="…"` becomes `ToolTip.Tip="…"`, and `Visibility` bound through a converter becomes
  `IsVisible="{Binding …}"`.
- Triggers become selectors: `IsMouseOver` is `:pointerover`, a `DataTrigger` is a class that is
  bound (`Classes.failed="{Binding HasFailed}"`) with a style for it.
- Icons keep their glyph strings. They now come from a font of Meerkat that has only the icons listed
  under [Icons](building-widgets.md#icons); another code point shows nothing.
- Do not name `Segoe UI` or `Consolas`: use `Overlay.UiFont` and `Overlay.MonoFont`, which also
  name fonts other systems have.

[Porting a view to Avalonia](porting-views.md) lists the translations in full, with the defaults
that differ and what silently behaves differently. It was written for the views of Meerkat itself
and applies to those of a plugin just the same.

## 4. What only Windows has

A plugin that calls Windows directly (the registry, `user32`, Windows services) still builds and
works on Windows. Where Meerkat runs on another system the plugin is loaded as well, and fails once
it gets to that code. Guard it with `OperatingSystem.IsWindows()`, and let the widget say in its
status what it cannot do elsewhere.

## Versions side by side

Meerkat up to 1.19 loads plugins built against 1.x only, and a Meerkat that brings the contracts 2.x
those built against 2.x only. A plugin that has to serve both is built twice, from two branches or
two project files, and installed in the version that fits.

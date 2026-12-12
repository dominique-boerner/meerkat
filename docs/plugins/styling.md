# Styling

A page looks like the ones Meerkat comes with when it takes its colours, fonts and control themes from the theme of the shell.
The [storybook](https://dominique-boerner.github.io/meerkat/storybook/) shows each of them live in the browser, in both looks, with the XAML to copy.

`Meerkat.Abstractions` ships the theme used by the shell (`Themes/OverlayTheme.axaml`). Buttons, text
boxes, combo boxes, check boxes, sliders and scroll bars are styled automatically. Reference colors,
fonts and named styles with `DynamicResource` so your widget matches the rest of Meerkat:

```xml
<TextBlock Text="12 running"
           Foreground="{DynamicResource Overlay.TextMuted}"
           FontFamily="{DynamicResource Overlay.MonoFont}" />
<Button Theme="{DynamicResource Overlay.IconButton}" Content="&#xE72C;" ToolTip.Tip="Refresh" />
```

Meerkat has a dark and a light look, and the user chooses between them. The colours of the theme exist
for both, so a view that takes them with `DynamicResource` follows without doing anything.
`StaticResource` keeps the colour it found first, and a colour written
out (`#FF1C1F26`) is the same in both looks. Where a view needs a colour the theme does not have, give
it once for each look:

```xml
<UserControl.Resources>
    <ResourceDictionary>
        <ResourceDictionary.ThemeDictionaries>
            <ResourceDictionary x:Key="Dark">
                <SolidColorBrush x:Key="CodeSurface" Color="#FF0F1115" />
            </ResourceDictionary>
            <ResourceDictionary x:Key="Light">
                <SolidColorBrush x:Key="CodeSurface" Color="#FFF6F7F9" />
            </ResourceDictionary>
        </ResourceDictionary.ThemeDictionaries>
    </ResourceDictionary>
</UserControl.Resources>
```

Commonly used keys:

| Kind | Keys |
|---|---|
| Brushes | `Overlay.Text`, `Overlay.TextMuted`, `Overlay.Accent`, `Overlay.OnAccent`, `Overlay.Success`, `Overlay.Warning`, `Overlay.Danger`, `Overlay.SuccessSurface`, `Overlay.WarningSurface`, `Overlay.DangerSurface`, `Overlay.SurfaceRaised`, `Overlay.Border`, `Overlay.Hover`, `Overlay.CardSurface`, `Overlay.FieldSurface` |
| Fonts | `Overlay.UiFont`, `Overlay.MonoFont`, `Overlay.IconFont` |
| Control themes | `Overlay.Button`, `Overlay.PrimaryButton`, `Overlay.IconButton`, `Overlay.Chip`, `Overlay.Segment`, `Overlay.Meter`, `Overlay.Info`, `Overlay.SectionTitle`, `Overlay.ColumnHeader`, `Overlay.Hint`, `Overlay.FormLabel`, `Overlay.Switch`, `Overlay.LinkButton`, `Overlay.Fold`, `Overlay.Card`, `Overlay.SettingsCard` |

A named style is a control theme, set with `Theme`, and an element has only one. For variations of
your own on top of it, use classes and a style in your view: `<TextBlock Classes="value" />` with
`<Style Selector="TextBlock.value">`.

## What a page of settings is built from

Meerkat draws the options of a widget as rows in a card. A section the widget draws itself, in
`CreateSection()`, is built from the same parts, so it reads as part of the page. They are in the
contracts since 2.6, and the storybook shows them in its group
[*Settings*](https://dominique-boerner.github.io/meerkat/storybook/?story=Settings/Overview):

```xml
<UserControl xmlns="https://github.com/avaloniaui"
             xmlns:settings="using:Meerkat.Abstractions.Settings">
    <Border Theme="{DynamicResource Overlay.SettingsCard}">
        <StackPanel>
            <settings:SettingRow Title="Watch the build" Hint="Asks the server once a minute.">
                <ToggleButton Theme="{DynamicResource Overlay.Switch}" IsChecked="{Binding Watches}" />
            </settings:SettingRow>
            <settings:SettingRow Title="Server">
                <Button Theme="{DynamicResource Overlay.LinkButton}" Content="Sign in" Command="{Binding SignInCommand}" />
            </settings:SettingRow>
        </StackPanel>
    </Border>
</UserControl>
```

- `SettingRow` is one setting: its `Title`, a `Hint` below it that says what it does, and as its
  content the control that sets it, which stands at the right. `IsChanged` marks the row with a dot.
  A row draws a line above itself.
- `Overlay.SettingsCard` is the card that holds rows; the line of its first row lies on its edge.
  `Overlay.Card` is the same card with room around what it holds, for anything else.
- `Overlay.Switch` makes a `ToggleButton` a switch, `Overlay.Fold` makes it the line that opens and
  closes what is below it, and `Overlay.LinkButton` makes a `Button` a link.
- `Overlay.CardSurface` is the surface of a card and `Overlay.FieldSurface` the one of a field in it.

## Icons

`Icon` of a widget or an alert, and every text in `Overlay.IconFont`, is a glyph of the icon font
that comes with the theme. It has these icons, at the code points they have in Segoe Fluent Icons,
and no others; a code point that is not in the list shows nothing:

| Code point | Icon | Code point | Icon | Code point | Icon |
|---|---|---|---|---|---|
| `E70B` | QuickNote | `E74D` | Delete | `E8BB` | ChromeClose |
| `E70D` | ChevronDown | `E765` | KeyboardClassic | `E8D7` | Permissions |
| `E70E` | ChevronUp | `E768` | Play | `E8F4` | NewFolder |
| `E710` | Add | `E769` | Pause | `E8FD` | BulletedList |
| `E711` | Cancel | `E76C` | ChevronRight | `E916` | Stopwatch |
| `E712` | More | `E774` | Globe | `E930` | Completed |
| `E713` | Setting | `E7B8` | Package | `E943` | Code |
| `E718` | Pin | `E7BA` | Warning | `E977` | PC1 |
| `E71A` | Stop | `E7C3` | Page | `E9D9` | Diagnostic |
| `E721` | Search | `E823` | Recent | `E9F9` | ReportDocument |
| `E72C` | Refresh | `E838` | FolderOpen | `EA18` | Shield |
| `E72E` | Lock | `E840` | Pinned | `EA39` | ErrorBadge |
| `E738` | Remove | `E8A5` | Document | `ED1A` | Hide |
| `E73A` | CheckboxComposite | `E8A7` | OpenInNewWindow | `EDA2` | HardDrive |
| `E73E` | CheckMark | `E8B7` | Folder | | |
| `E749` | Print | | | | |

For an icon that is not among them, a plugin brings a font of its own as an `AvaloniaResource` and
names it in its view; the `Icon` of the widget itself can only be one of the list.

The panel provides the background; your view only provides the content. The page is about 640
device-independent pixels wide and 540 high until the user drags the panel larger, and it can be as
narrow as 480.

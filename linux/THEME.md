# Porting a view to Avalonia

Avalonia 12.2.1. The WPF views in `src/` are the model; the Linux views live next to the file-linked logic in
`linux/src/<project>/Views/`.

## The theme

An application loads it like this (`linux/tools/Meerkat.Screenshots/ScreenshotApp.axaml` does exactly that):

```xml
<Application ... RequestedThemeVariant="Dark">
    <Application.Styles>
        <StyleInclude Source="avares://Meerkat.Abstractions/Themes/OverlayTheme.axaml" />
    </Application.Styles>
</Application>
```

It brings Avalonia's Simple theme along for everything it does not restyle, so add no other base theme.
Windows get `Overlay.UiFont`, size 12 and `Overlay.Text`; do not copy `FontFamily="Segoe UI"` from WPF.

### Resource keys

All keys of the WPF theme exist under the same names.

| Kind | Keys |
| --- | --- |
| Brushes | `Overlay.Surface`, `SurfaceSolid`, `SurfaceRaised`, `Hover`, `Border`, `Text`, `TextMuted`, `Accent`, `OnAccent`, `Success`, `Warning`, `WarningSurface`, `Danger`, `DangerSurface` (each with the `Overlay.` prefix) |
| Fonts | `Overlay.MonoFont`, `Overlay.IconFont`, new: `Overlay.UiFont` |
| TextBlock | `Overlay.ColumnHeader`, `Overlay.Hint`, `Overlay.SectionTitle`, `Overlay.FormLabel` |
| Buttons | `Overlay.Button`, `Overlay.PrimaryButton`, `Overlay.IconButton`, `Overlay.Chip` (ToggleButton), `Overlay.Segment` (RadioButton) |
| Other | `Overlay.Meter` (ProgressBar), `Overlay.Info` (ContentControl), `Overlay.ScrollThumb`, `Overlay.TransparentRepeatButton`, `Overlay.SliderFill`, `Overlay.TextBoxMenu` |

Styled without a key, as in WPF: `Button`, `TextBox`, `CheckBox`, `ComboBox`, `ComboBoxItem`, `ScrollBar`,
`Slider` (horizontal only), `ToolTip`.

### Named styles are ControlThemes

There are no `Overlay.*` style classes. Each named WPF style is a `ControlTheme` with the same key,
TextBlock styles included:

```xml
<!-- WPF -->
<Button Style="{DynamicResource Overlay.IconButton}" Content="&#xE72C;" ToolTip="Refresh" />
<!-- Avalonia -->
<Button Theme="{DynamicResource Overlay.IconButton}" Content="&#xE72C;" ToolTip.Tip="Refresh" />
```

`BasedOn` works in a view:

```xml
<ControlTheme x:Key="RowButton" TargetType="Button" BasedOn="{StaticResource Overlay.IconButton}">
    <Setter Property="FontSize" Value="13" />
    <Style Selector="^:pointerover">...</Style>
</ControlTheme>
```

An element has only one `Theme`. For a view's own variations on top of it (WPF: a local `Style` with
`BasedOn`) use classes: `<TextBlock Classes="value" />` with `<Style Selector="TextBlock.value">`.

### Icons

Keep the glyph strings of WPF (`&#xE713;`, `""`) and set `FontFamily="{DynamicResource Overlay.IconFont}"`.
`Overlay.IconButton` already does. The font has Fluent UI System Icons (MIT) at the Segoe code points that
`src/`, `samples/`, `templates/` and the docs use, and nothing else: **any other code point shows no icon**.
To add one, add a line to `linux/tools/IconFont/generate.py` and run it (see its head).
`... Meerkat.Screenshots -- theme-icons` shows all of them.

## Precedence: where WPF habits break

From strongest to weakest: value on the element, style in `Styles`, `ControlTheme`.

* A value written on an element **cannot be changed by a class or a style**. Where a WPF trigger overrode
  `Fill="..."` on the element, move that default into a style (see below). This fails silently.
* A style of the view beats the theme: `<Style Selector="Button">` changes every button in it, icon buttons too.
* Inside a `ControlTemplate` it is different: a value in the template *can* be overridden by a selector with a
  state or class (`^:pointerover /template/ Border#Chrome`).
* Styles reach elements of `DataTemplate`s, but reach into a control template only through `/template/`.

## Triggers

| WPF | Avalonia |
| --- | --- |
| `Trigger IsMouseOver` / `IsPressed` | `:pointerover` / `:pressed` |
| `IsEnabled=False` | `:disabled` |
| `IsChecked=True` / `False` | `:checked` / `:unchecked` |
| `IsKeyboardFocused`, `IsKeyboardFocusWithin` | `:focus`, `:focus-within` |
| `IsSelected` of a list item | `:selected` |
| `Trigger` on another property | `[IsReadOnly=True]` |
| `Setter TargetName="X"` in a template | `<Style Selector="^:pointerover /template/ Border#X">` |
| `DataTrigger` | `Classes.name="{Binding ...}"` plus a style for `.name` |
| `MultiDataTrigger` | several classes and a selector `.a.b` |

A `DataTrigger` on an enum, a flag and a changing glyph:

```xml
<UserControl.Styles>
    <Style Selector="Ellipse.status">                 <!-- the default is a style, not an attribute -->
        <Setter Property="Fill" Value="{DynamicResource Overlay.TextMuted}" />
    </Style>
    <Style Selector="Ellipse.status.error">
        <Setter Property="Fill" Value="{DynamicResource Overlay.Danger}" />
    </Style>
    <Style Selector="TextBlock.chevron">
        <Setter Property="Text" Value="&#xE76C;" />
    </Style>
    <Style Selector="TextBlock.chevron.open">
        <Setter Property="Text" Value="&#xE70D;" />
    </Style>
</UserControl.Styles>
...
<Ellipse Classes="status"
         Classes.error="{Binding State, Converter={x:Static ObjectConverters.Equal},
                                 ConverterParameter={x:Static demo:DemoState.Crashed}}" />
<TextBlock Classes="chevron" Classes.open="{Binding IsExpanded}" />
```

The parameter has to be `{x:Static ...}`: the text `Crashed` is never equal to the enum value.
For negation use `{Binding !Flag}`. All of this runs in `Shots/ThemeGalleryView.axaml`.

## Visibility

* `Visibility="{Binding X, Converter={StaticResource BoolToVisibility}}"` is `IsVisible="{Binding X}"`.
* A binding that cannot resolve leaves `IsVisible` **true**. Where WPF says `FallbackValue=Collapsed`, write
  `FallbackValue=False`.
* "Hide when null" (`DataTrigger Value="{x:Null}"`):
  `IsVisible="{Binding X, Converter={x:Static ObjectConverters.IsNotNull}}"`. A `ContentControl` builds its
  `ContentTemplate` for null content here too, so it needs this.
* There is no `Hidden`; use `Opacity="0"` with `IsHitTestVisible="False"`.

## Other translations

| WPF | Avalonia |
| --- | --- |
| `*.xaml`, WPF namespace | `*.axaml`, `xmlns="https://github.com/avaloniaui"` |
| `local` namespace `clr-namespace:X` | `using:X` |
| `ToolTip`, `ToolTipService.InitialShowDelay`, `.ShowOnDisabled` | `ToolTip.Tip`, `ToolTip.ShowDelay`, `ToolTip.ShowOnDisabled` |
| `PasswordBox` | `TextBox PasswordChar="●"` |
| `RelativeSource AncestorType=Window` | `{Binding $parent[Window].DataContext.X}` |
| `ElementName=Root` | the same, or `{Binding #Root.DataContext.X}` |
| `x:Name` in a template trigger | `Name`, selected as `Type#Name` |
| `Style.Triggers` on `ListBoxItem`, `ItemContainerStyle` | `ItemContainerTheme` (a ControlTheme) or `ListBox ListBoxItem` selectors |
| `DropShadowEffect Direction/ShadowDepth` | `DropShadowEffect OffsetX/OffsetY`, or `BoxShadow` on a `Border` |
| `WindowStyle="None"`, `ResizeMode="NoResize"` | `WindowDecorations="None"`, `CanResize="False"` |
| `AllowsTransparency="True"` | `TransparencyLevelHint="Transparent"` and `Background="Transparent"` |
| `PreviewKeyDown` | `AddHandler(KeyDownEvent, handler, RoutingStrategies.Tunnel)` in code |
| `MouseDoubleClick`, `MouseLeftButtonUp` | `DoubleTapped`, `PointerReleased` |
| `DependencyProperty`, `OnRender` | `StyledProperty`, `Render(DrawingContext)` with `AffectsRender` |
| `SetResourceReference(p, key)` | `Bind(p, this.GetResourceObservable(key))` |
| `Dispatcher.BeginInvoke` | `Dispatcher.UIThread.Post` |
| `OpenFileDialog`, `OpenFolderDialog` | `TopLevel.GetTopLevel(this).StorageProvider` |
| `Keyboard.ClearFocus()` | `TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null)` |

Defaults that differ:

* `TextBox.Text` writes back **on every key** here; WPF waits until the box loses focus. Where that matters,
  write `UpdateSourceTrigger=LostFocus`.
* `ScrollViewer.VerticalScrollBarVisibility` is `Auto` (WPF: `Visible`). The bar takes 8 units of the layout,
  as on Windows.
* A `ControlTemplate` needs `ContentPresenter Content="{TemplateBinding Content}"` (and usually
  `ContentTemplate`) spelled out.

## Avalonia 12 pitfalls

Warnings are errors, so obsolete members of older samples break the build:

* `Watermark` is now `PlaceholderText`.
* `Window.SystemDecorations` is now `WindowDecorations`.
* `Bitmap.Save(path)` is obsolete; pass `new PngBitmapEncoderOptions()`.
* Clipboard text: `SetTextAsync`/`TryGetTextAsync` are extensions in `Avalonia.Input.Platform`.
* Drag and drop: `DragDrop.DoDragDropAsync`.
* Bindings are reflection bindings (`AvaloniaUseCompiledBindingsByDefault=false`): a typo compiles and only
  shows up as a warning when the view runs. The screenshot tool prints these warnings.
* Give code-behind classes `x:Class` and call `InitializeComponent()`; do not write that method yourself.

## Fonts

Linux has no Segoe UI, Cascadia Mono or Consolas. The chains start with the Windows fonts and go on with
Ubuntu, Cantarell, Noto and DejaVu, so **text widths differ from computer to computer**. DejaVu is
clearly wider than Segoe UI: what fits with it fits elsewhere. Avoid fixed widths that were measured
for Segoe UI, or give them room and `TextTrimming`.

## Screenshots

No display needed. From the root of the repository:

```sh
dotnet run --project linux/tools/Meerkat.Screenshots                  # everything
dotnet run --project linux/tools/Meerkat.Screenshots -- docker        # names containing "docker"
dotnet run --project linux/tools/Meerkat.Screenshots -- --list
```

PNGs land in `linux/artifacts/screenshots/` (ignored by Git), at 2 pixels per unit (`--scale 1` for real size).
Warnings printed under a file name are mostly broken bindings: read them.

To add shots, create **a file of your own** in `linux/tools/Meerkat.Screenshots/Shots/`. It is found by itself,
and the tool already references every project in `linux/src/`.

```csharp
using Meerkat.Widgets.Docker.Views;

namespace Meerkat.Screenshots.Shots;

internal sealed class DockerShots : IShots
{
    public IEnumerable<Shot> Shots() => [Widget("docker-widget")];

    private static Shot Widget(string name)
    {
        // Your own helper: the real view model on top of fake providers.
        var model = new Lazy<DockerWidgetViewModel>(DockerDemo.CreateViewModel);
        return new Shot(name, () => new DockerWidgetView { DataContext = model.Value })
        {
            Width = 460,
            // Runs after the window is shown: load data, hover, focus, open a drop-down.
            Prepare = window => model.Value.RefreshAsync(),
        };
    }
}
```

`DockerDemo` and `RefreshAsync` stand for whatever your widget needs. Build the view model inside `Create` (the
`Lazy` does), not in `Shots()`: only there is an application running. Without a `Height` the window is as high as
its content; set one when a drop-down or tooltip has to fit. A `Create` that returns a `Window` is shown as it
is. Popups render inside the window. `Shots/ThemeGalleryShots.cs` shows hover, focus, drop-down and tooltip.

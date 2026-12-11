# Components

What a page of a widget is built from, as it looks in Meerkat: each group is shown in the dark and in
the light look, with the XAML that draws it. The pictures are drawn from the XAML on this page by
the tests of Meerkat, so what you copy is what you see.

The keys and what they are for are listed under [Styling](styling.md). Everything here comes with
the package of the contracts; a view needs no style of its own for it.

## Text

![Titles, labels and texts in the dark look](../images/components-text-dark.png)
![The same in the light look](../images/components-text-light.png)

```xml
<StackPanel Spacing="6">
    <TextBlock Theme="{DynamicResource Overlay.SectionTitle}" Text="Section title" />
    <TextBlock Theme="{DynamicResource Overlay.FormLabel}" Text="Form label" />
    <TextBlock Theme="{DynamicResource Overlay.ColumnHeader}" Text="COLUMN HEADER" />
    <TextBlock Text="Text as it is: 12 running" />
    <TextBlock Text="Muted: updated 4 min ago"
               Foreground="{DynamicResource Overlay.TextMuted}" />
    <TextBlock Text="Mono: shop/api:2.1"
               FontFamily="{DynamicResource Overlay.MonoFont}" />
    <TextBlock Theme="{DynamicResource Overlay.Hint}"
               Text="A hint says what a field is for." />
</StackPanel>
```

A `TextBlock` without a theme has the font, the size and the colour of the shell. `Overlay.Hint`
cuts a text that does not fit and ends it with an ellipsis.

## Buttons

![Buttons, chips and segments in the dark look](../images/components-buttons-dark.png)
![The same in the light look](../images/components-buttons-light.png)

```xml
<StackPanel Spacing="12">
    <StackPanel Orientation="Horizontal" Spacing="8">
        <Button Content="Button" />
        <Button Theme="{DynamicResource Overlay.PrimaryButton}" Content="Primary" />
        <Button Content="Disabled" IsEnabled="False" />
        <Button Theme="{DynamicResource Overlay.IconButton}"
                Content="&#xE72C;"
                ToolTip.Tip="Refresh" />
    </StackPanel>
    <StackPanel Orientation="Horizontal" Spacing="4">
        <ToggleButton Theme="{DynamicResource Overlay.Chip}"
                      Content="stdout"
                      IsChecked="True" />
        <ToggleButton Theme="{DynamicResource Overlay.Chip}" Content="stderr" />
    </StackPanel>
    <StackPanel Orientation="Horizontal">
        <RadioButton Theme="{DynamicResource Overlay.Segment}"
                     GroupName="Look"
                     Content="System" IsChecked="True" />
        <RadioButton Theme="{DynamicResource Overlay.Segment}"
                     GroupName="Look"
                     Content="Dark" />
        <RadioButton Theme="{DynamicResource Overlay.Segment}"
                     GroupName="Look"
                     Content="Light" />
    </StackPanel>
</StackPanel>
```

- A `Button` without a theme is `Overlay.Button`. A page has at most one `Overlay.PrimaryButton`:
  what the user most likely came for.
- `Overlay.IconButton` shows a glyph of the [icon font](styling.md#icons) and needs a tip that says
  what it does.
- `Overlay.Chip` is a `ToggleButton` for a filter that is on or off. `Overlay.Segment` is a
  `RadioButton` for one choice out of a few; the buttons of one choice share a `GroupName`.

## Fields

![A text box, a combo box, check boxes and a slider in the dark look](../images/components-fields-dark.png)
![The same in the light look](../images/components-fields-light.png)

```xml
<StackPanel Spacing="10" Width="300" HorizontalAlignment="Left">
    <TextBox Text="shop-core" />
    <TextBox Watermark="Name of the repository" />
    <ComboBox SelectedIndex="0" HorizontalAlignment="Stretch">
        <ComboBoxItem Content="Every minute" />
        <ComboBoxItem Content="Every five minutes" />
    </ComboBox>
    <CheckBox Content="Only on this computer" IsChecked="True" />
    <CheckBox Content="Also on battery power" />
    <Slider Minimum="0" Maximum="100" Value="40" />
</StackPanel>
```

These need no theme: a `TextBox`, `ComboBox`, `CheckBox`, `Slider` and `ScrollBar` in a view look
like this. What a widget lets the user set is better described than drawn, though: see
[Settings](settings.md), which Meerkat draws like its own pages.

## Meters and explanations

![Three meters and a label with an explanation in the dark look](../images/components-meters-dark.png)
![The same in the light look](../images/components-meters-light.png)

```xml
<StackPanel Spacing="10" Width="300" HorizontalAlignment="Left">
    <ProgressBar Theme="{DynamicResource Overlay.Meter}" Value="35" />
    <ProgressBar Theme="{DynamicResource Overlay.Meter}"
                 Value="80"
                 Foreground="{DynamicResource Overlay.Warning}" />
    <ProgressBar Theme="{DynamicResource Overlay.Meter}"
                 Value="96"
                 Foreground="{DynamicResource Overlay.Danger}" />
    <StackPanel Orientation="Horizontal">
        <TextBlock Theme="{DynamicResource Overlay.FormLabel}" Text="Scan daily at" />
        <ContentControl Theme="{DynamicResource Overlay.Info}"
                        ToolTip.Tip="The scan runs once a day, at this time." />
    </StackPanel>
</StackPanel>
```

`Overlay.Meter` is a thin line for how full something is; its colour says how much that matters.
`Overlay.Info` is a small "i" beside a label. What it has to say is its tip, so that a page stays
free of explanations.

## Colours

![The surfaces and the colours for fine, warning and trouble in the dark look](../images/components-colours-dark.png)
![The same in the light look](../images/components-colours-light.png)

```xml
<StackPanel Spacing="6" Width="320" HorizontalAlignment="Left">
    <Border Background="{DynamicResource Overlay.SurfaceRaised}"
            BorderBrush="{DynamicResource Overlay.Border}"
            BorderThickness="1"
            CornerRadius="6"
            Padding="10,6">
        <TextBlock Text="SurfaceRaised with Border" />
    </Border>
    <Border Background="{DynamicResource Overlay.Hover}"
            CornerRadius="6"
            Padding="10,6">
        <TextBlock Text="Hover" />
    </Border>
    <Border Background="{DynamicResource Overlay.SuccessSurface}"
            CornerRadius="6"
            Padding="10,6">
        <TextBlock Text="Success on SuccessSurface"
                   Foreground="{DynamicResource Overlay.Success}" />
    </Border>
    <Border Background="{DynamicResource Overlay.WarningSurface}"
            CornerRadius="6"
            Padding="10,6">
        <TextBlock Text="Warning on WarningSurface"
                   Foreground="{DynamicResource Overlay.Warning}" />
    </Border>
    <Border Background="{DynamicResource Overlay.DangerSurface}"
            CornerRadius="6"
            Padding="10,6">
        <TextBlock Text="Danger on DangerSurface"
                   Foreground="{DynamicResource Overlay.Danger}" />
    </Border>
    <Border Background="{DynamicResource Overlay.Accent}"
            CornerRadius="6"
            Padding="10,6">
        <TextBlock Text="OnAccent on Accent"
                   Foreground="{DynamicResource Overlay.OnAccent}" />
    </Border>
</StackPanel>
```

Taken with `DynamicResource`, a colour follows the look the user chose. The panel provides the
background of a page; a view draws a surface only for what is to stand out from it.

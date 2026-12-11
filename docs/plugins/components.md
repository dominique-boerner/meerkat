# Components

What a page of a widget is built from, as it looks in Meerkat: each group is shown in the dark and in
the light look, with the XAML or the C# that draws it. The pictures are drawn from the examples on
this page by the tests of Meerkat, so what you copy is what you see.

The groups in XAML can be tried in the browser, in both looks and with their XAML to change, in the
[storybook](https://dominique-boerner.github.io/meerkat/storybook/).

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

## Options of the settings

What a widget lets the user set it describes, and Meerkat draws it as a row of the settings: the
title and the hint at the left, what is set at the right. Each kind of option is shown here with
the lines that describe it; [Settings of a widget](settings.md) says where they go and what each
property means.

### A switch

![A row with a switch that is on in the dark look](../images/components-toggle-dark.png)
![The same in the light look](../images/components-toggle-light.png)

```csharp
new WidgetToggleOption
{
    Title = "Show stopped containers",
    Hint = "They are listed below the running ones.",
    Get = () => _settings.ShowStopped,
    Set = value => _settings.ShowStopped = value,
    Default = true,
},
```

`WidgetToggleOption`: something that is on or off.

### A choice of a few

![A row with three answers as buttons side by side in the dark look](../images/components-choice-dark.png)
![The same in the light look](../images/components-choice-light.png)

```csharp
new WidgetChoiceOption
{
    Title = "Refresh",
    Hint = "How often the containers are read.",
    Choices = [new WidgetChoice("fast", "Every 5 s"), new WidgetChoice("normal", "Every 30 s"), new WidgetChoice("slow", "Every 5 min")],
    Get = () => _settings.Refresh,
    Set = value => _settings.Refresh = value,
    Default = "normal",
},
```

`WidgetChoiceOption` with up to three answers, which stand side by side.

### A choice of many

![A row with a list to choose from in the dark look](../images/components-choices-dark.png)
![The same in the light look](../images/components-choices-light.png)

```csharp
new WidgetChoiceOption
{
    Title = "Report from",
    Hint = "The least a finding has to be to turn the chip red.",
    Choices =
    [
        new WidgetChoice("low", "Low"),
        new WidgetChoice("medium", "Medium"),
        new WidgetChoice("high", "High"),
        new WidgetChoice("critical", "Critical"),
    ],
    Get = () => _settings.ReportFrom,
    Set = value => _settings.ReportFrom = value,
    Default = "high",
},
```

The same `WidgetChoiceOption` with more than three answers becomes a list.

### A text

![A row with a field that holds a path in the dark look](../images/components-textfield-dark.png)
![The same in the light look](../images/components-textfield-light.png)

```csharp
new WidgetTextOption
{
    Title = "Folder",
    Hint = "Where the notes are kept.",
    Placeholder = "A folder of yours",
    IsCode = true,
    Get = () => _settings.Folder,
    Set = value =>
    {
        if (value.Length == 0)
        {
            return "The notes need a folder.";
        }

        _settings.Folder = value;
        return null;
    },
},
```

`WidgetTextOption`: handed over when the user leaves the field or presses Enter. What `Set`
returns is shown below the field as what is wrong with the text; null says it was stored.
`IsCode` shows it in the monospaced font.

### An account

![A row with the field for an account, one of two accounts chosen in the dark look](../images/components-account-dark.png)
![The same in the light look](../images/components-account-light.png)

```csharp
new WidgetAccountOption
{
    Title = "Sign-in",
    Hint = "Deployments reads your releases with this account.",
    Kind = AccountKind.Token,
    Get = () => _settings.AccountId,
    Set = value => _settings.AccountId = value,
},
```

`WidgetAccountOption`: the user chooses one of their accounts or adds one on the spot; sign-in
details are never typed into the widget itself. On a page or a section a widget draws itself, the
same field is the control `AccountInput`, see [Accounts](services.md#accounts).

### Something to press

![A row with a button in the dark look](../images/components-action-dark.png)
![The same in the light look](../images/components-action-light.png)

```csharp
new WidgetActionOption
{
    Title = "Connection",
    Hint = "Signs in with the chosen account and reads one repository.",
    Label = "Test connection",
    Run = _ => Task.FromResult(WidgetActionResult.Success("Connected")),
},
```

`WidgetActionOption` with `Run`: a button that is busy while the action runs and then says how it
went, in a sentence.

### A link

![A row with a link that opens a page in the browser in the dark look](../images/components-link-dark.png)
![The same in the light look](../images/components-link-light.png)

```csharp
new WidgetActionOption
{
    Title = "Where to get a token",
    Hint = "Needs the scope repo.",
    Label = "Create a token on github.com",
    Url = new Uri("https://github.com/settings/tokens/new?scopes=repo"),
},
```

`WidgetActionOption` with `Url` instead of `Run`: a link that opens in the browser of the user.

### A list

![A row with two entries of a port and a name, and a row that adds one in the dark look](../images/components-list-dark.png)
![The same in the light look](../images/components-list-light.png)

```csharp
new WidgetListOption
{
    Title = "Ports to watch",
    Hint = "A dot turns red when nothing answers on the port.",
    Columns = [new WidgetListColumn("Port") { IsCode = true, IsShort = true }, new WidgetListColumn("Name")],
    Get = () => [.. _settings.Ports.Select(port => (IReadOnlyList<string>)[port.Number, port.Name])],
    Add = texts =>
    {
        if (!int.TryParse(texts[0], out var number) || number is < 1 or > 65535)
        {
            return "Port must be a number between 1 and 65535.";
        }

        _settings.Ports.Add((texts[0], texts[1]));
        return null;
    },
    Remove = index => _settings.Ports.RemoveAt(index),
},
```

`WidgetListOption`: rows the user adds by typing and removes with a click. An entry has one or two
texts and is not edited in place.

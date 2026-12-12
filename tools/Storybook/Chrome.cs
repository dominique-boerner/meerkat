namespace Meerkat.Storybook;

/// <summary>The XAML of the storybook itself: its page, and the parts it is filled with.</summary>
internal static class Chrome
{
    public const string Page = """
        <Grid Background="{DynamicResource Overlay.SurfaceSolid}">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="304" />
                <ColumnDefinition Width="*" MinWidth="360" />
                <ColumnDefinition Width="Auto" />
                <ColumnDefinition Width="440" MinWidth="300" MaxWidth="1100" />
            </Grid.ColumnDefinitions>
            <Grid.Resources>
                <!-- A line of the list at the left. -->
                <ControlTheme x:Key="Story" TargetType="RadioButton">
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="Foreground" Value="{DynamicResource Overlay.Text}" />
                    <Setter Property="FontSize" Value="14.5" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Margin" Value="0,1" />
                    <Setter Property="Template">
                        <ControlTemplate>
                            <Border Background="{TemplateBinding Background}" CornerRadius="7" Padding="12,8">
                                <ContentPresenter Content="{TemplateBinding Content}" Foreground="{TemplateBinding Foreground}" />
                            </Border>
                        </ControlTemplate>
                    </Setter>
                    <Style Selector="^:pointerover">
                        <Setter Property="Background" Value="{DynamicResource Overlay.Hover}" />
                    </Style>
                    <Style Selector="^:checked">
                        <Setter Property="Background" Value="{DynamicResource Overlay.Hover}" />
                        <Setter Property="FontWeight" Value="SemiBold" />
                    </Style>
                </ControlTheme>
                <!-- A tab of the panel at the right. -->
                <ControlTheme x:Key="Tab" TargetType="RadioButton">
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="BorderBrush" Value="Transparent" />
                    <Setter Property="Foreground" Value="{DynamicResource Overlay.TextMuted}" />
                    <Setter Property="FontSize" Value="14" />
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="Template">
                        <ControlTemplate>
                            <Border Background="{TemplateBinding Background}"
                                    BorderBrush="{TemplateBinding BorderBrush}"
                                    BorderThickness="1"
                                    CornerRadius="7"
                                    Padding="12,6">
                                <ContentPresenter Content="{TemplateBinding Content}" Foreground="{TemplateBinding Foreground}" />
                            </Border>
                        </ControlTemplate>
                    </Setter>
                    <Style Selector="^:pointerover">
                        <Setter Property="Foreground" Value="{DynamicResource Overlay.Text}" />
                    </Style>
                    <Style Selector="^:checked">
                        <Setter Property="Background" Value="{DynamicResource Overlay.SurfaceRaised}" />
                        <Setter Property="BorderBrush" Value="{DynamicResource Overlay.Border}" />
                        <Setter Property="Foreground" Value="{DynamicResource Overlay.Text}" />
                        <Setter Property="FontWeight" Value="SemiBold" />
                    </Style>
                </ControlTheme>
                <!-- The XAML to type into: only the caret and what is selected, as the text below it has the colours. -->
                <ControlTheme x:Key="Bare" TargetType="TextBox">
                    <Setter Property="Background" Value="Transparent" />
                    <Setter Property="Foreground" Value="Transparent" />
                    <Setter Property="CaretBrush" Value="#FFE6E8EB" />
                    <Setter Property="SelectionBrush" Value="#557CC4FF" />
                    <Setter Property="Template">
                        <ControlTemplate>
                            <TextPresenter Name="PART_TextPresenter"
                                           Text="{TemplateBinding Text, Mode=TwoWay}"
                                           CaretIndex="{TemplateBinding CaretIndex}"
                                           SelectionStart="{TemplateBinding SelectionStart}"
                                           SelectionEnd="{TemplateBinding SelectionEnd}"
                                           TextWrapping="{TemplateBinding TextWrapping}"
                                           LineHeight="{TemplateBinding LineHeight}"
                                           SelectionBrush="{TemplateBinding SelectionBrush}"
                                           CaretBrush="{TemplateBinding CaretBrush}" />
                        </ControlTemplate>
                    </Setter>
                </ControlTheme>
                <!-- A card of an overview, which leads to its component. -->
                <ControlTheme x:Key="Card" TargetType="Button">
                    <Setter Property="Cursor" Value="Hand" />
                    <Setter Property="BorderBrush" Value="{DynamicResource Overlay.Border}" />
                    <Setter Property="Template">
                        <ControlTemplate>
                            <Border BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="10" ClipToBounds="True">
                                <ContentPresenter Content="{TemplateBinding Content}" />
                            </Border>
                        </ControlTemplate>
                    </Setter>
                    <Style Selector="^:pointerover">
                        <Setter Property="BorderBrush" Value="{DynamicResource Overlay.Accent}" />
                    </Style>
                </ControlTheme>
                <!-- The dots a component stands on, so that its own edges show. -->
                <DrawingBrush x:Key="Dots" TileMode="Tile" DestinationRect="0,0,18,18">
                    <DrawingBrush.Drawing>
                        <DrawingGroup>
                            <GeometryDrawing Brush="Transparent">
                                <GeometryDrawing.Geometry>
                                    <RectangleGeometry Rect="0,0,18,18" />
                                </GeometryDrawing.Geometry>
                            </GeometryDrawing>
                            <GeometryDrawing Brush="#338A919C">
                                <GeometryDrawing.Geometry>
                                    <EllipseGeometry Center="9,9" RadiusX="0.8" RadiusY="0.8" />
                                </GeometryDrawing.Geometry>
                            </GeometryDrawing>
                        </DrawingGroup>
                    </DrawingBrush.Drawing>
                </DrawingBrush>
            </Grid.Resources>

            <!-- The components, by their groups. -->
            <Border BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="0,0,1,0">
                <DockPanel>
                    <StackPanel DockPanel.Dock="Top" Margin="18,22,18,4" Spacing="20">
                        <StackPanel Orientation="Horizontal" Spacing="12" Margin="6,0,0,0">
                            <Viewbox Width="34" Height="34">
                                <Canvas Width="100" Height="100">
                                    <Path Stroke="#D9A35F" StrokeThickness="5" StrokeLineCap="Round" StrokeJoin="Round" Data="M70 29.75 A33 33 0 1 1 38 25.26" />
                                    <Path Stroke="#D9A35F" StrokeThickness="5" StrokeLineCap="Round" StrokeJoin="Round" Data="M42 78 C38 62 40 44 44 28 C45 16 50 8 57 8 C63 8 67 11 70 14 L77 17 C79 18 78 21 75 21 C69 21 63 21 60 23 C58 27 58 34 61 40 C63 44 66 46 69 46" />
                                    <Path Stroke="#D9A35F" StrokeThickness="5" StrokeLineCap="Round" StrokeJoin="Round" Data="M62 52 C66 60 66 70 60 78" />
                                </Canvas>
                            </Viewbox>
                            <StackPanel>
                                <TextBlock Text="Meerkat" FontSize="17" FontWeight="SemiBold" />
                                <TextBlock Text="Components for plugins" FontSize="13.5" Foreground="{DynamicResource Overlay.TextMuted}" />
                            </StackPanel>
                        </StackPanel>
                        <Panel>
                            <TextBox x:Name="Find" PlaceholderText="Find a component" FontSize="14" Padding="36,9,74,9" CornerRadius="8" />
                            <Canvas Width="16" Height="16" HorizontalAlignment="Left" VerticalAlignment="Center" Margin="13,0,0,0" IsHitTestVisible="False">
                                <Path Stroke="{DynamicResource Overlay.TextMuted}" StrokeThickness="1.5" StrokeLineCap="Round" Data="M11.5 6.5 A5 5 0 1 1 1.5 6.5 A5 5 0 1 1 11.5 6.5 M10.2 10.2 L14.2 14.2" />
                            </Canvas>
                            <StackPanel Orientation="Horizontal" Spacing="5" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,9,0" IsHitTestVisible="False">
                                <Border Background="{DynamicResource Overlay.SurfaceSolid}" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" CornerRadius="5" Padding="6,2">
                                    <TextBlock Text="Ctrl" FontSize="11.5" FontWeight="SemiBold" />
                                </Border>
                                <Border Background="{DynamicResource Overlay.SurfaceSolid}" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" CornerRadius="5" Padding="7,2">
                                    <TextBlock Text="K" FontSize="11.5" FontWeight="SemiBold" />
                                </Border>
                            </StackPanel>
                        </Panel>
                    </StackPanel>
                    <Border DockPanel.Dock="Bottom" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="0,1,0,0" Padding="24,13">
                        <TextBlock x:Name="Version" FontFamily="{DynamicResource Overlay.MonoFont}" FontSize="12" Foreground="{DynamicResource Overlay.TextMuted}" />
                    </Border>
                    <ScrollViewer>
                        <StackPanel x:Name="Tree" Margin="12,0,12,20" />
                    </ScrollViewer>
                </DockPanel>
            </Border>

            <DockPanel Grid.Column="1">
                <!-- Which story is on, and the look it is shown in. -->
                <Border DockPanel.Dock="Top" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="0,0,0,1" Padding="28,10">
                    <DockPanel>
                        <StackPanel DockPanel.Dock="Right" Orientation="Horizontal" Spacing="12">
                            <Border BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" CornerRadius="8" Padding="2">
                                <StackPanel Orientation="Horizontal">
                                    <RadioButton x:Name="Dark" Theme="{DynamicResource Overlay.Segment}" GroupName="StorybookLook" Content="Dark" />
                                    <RadioButton x:Name="Light" Theme="{DynamicResource Overlay.Segment}" GroupName="StorybookLook" Content="Light" />
                                    <RadioButton x:Name="Both" Theme="{DynamicResource Overlay.Segment}" GroupName="StorybookLook" Content="Side by side" />
                                </StackPanel>
                            </Border>
                            <Button x:Name="Copy" Content="Copy XAML" />
                        </StackPanel>
                        <StackPanel Orientation="Horizontal" Spacing="7" VerticalAlignment="Center">
                            <TextBlock x:Name="Group" Foreground="{DynamicResource Overlay.TextMuted}" VerticalAlignment="Center" />
                            <TextBlock Text="/" Foreground="{DynamicResource Overlay.TextMuted}" VerticalAlignment="Center" />
                            <TextBlock x:Name="Name" FontWeight="SemiBold" VerticalAlignment="Center" />
                            <Border x:Name="KeyChip" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" CornerRadius="5" Padding="7,2" Margin="8,0,0,0">
                                <TextBlock x:Name="Key" FontFamily="{DynamicResource Overlay.MonoFont}" FontSize="11.5" Foreground="{DynamicResource Overlay.TextMuted}" />
                            </Border>
                        </StackPanel>
                    </DockPanel>
                </Border>
                <ScrollViewer>
                    <StackPanel Margin="28,26,28,40" Spacing="18">
                        <StackPanel Spacing="8">
                            <TextBlock x:Name="Heading" FontSize="24" FontWeight="SemiBold" />
                            <TextBlock x:Name="Summary" FontSize="14.5" MaxWidth="760" HorizontalAlignment="Left" TextWrapping="Wrap" LineHeight="22" />
                        </StackPanel>
                        <StackPanel x:Name="Content" Spacing="18" />
                    </StackPanel>
                </ScrollViewer>
            </DockPanel>

            <!-- What draws the story, to change, with the rules for using it; what its group is about; and the keys it takes from the theme. -->
            <!-- The edge between the story and the panel, to drag. -->
            <GridSplitter Grid.Column="2" Width="7" ResizeDirection="Columns" Background="Transparent" Cursor="SizeWestEast" />
            <Border Grid.Column="3" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1,0,0,0">
                <DockPanel>
                    <Border DockPanel.Dock="Top" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="0,0,0,1" Padding="18,12">
                        <DockPanel>
                            <Button x:Name="Reset" DockPanel.Dock="Right" Content="Reset" IsVisible="False" VerticalAlignment="Center" />
                            <StackPanel Orientation="Horizontal" Spacing="4">
                                <RadioButton x:Name="ShowXaml" Theme="{StaticResource Tab}" GroupName="StorybookSide" Content="XAML" IsChecked="True" />
                                <RadioButton x:Name="ShowNotes" Theme="{StaticResource Tab}" GroupName="StorybookSide" Content="Notes" />
                                <RadioButton x:Name="ShowTokens" Theme="{StaticResource Tab}" GroupName="StorybookSide" Content="Tokens" />
                            </StackPanel>
                        </DockPanel>
                    </Border>
                    <Panel>
                        <ScrollViewer x:Name="XamlView">
                            <StackPanel Margin="20" Spacing="12">
                                <!-- The code is dark in both looks, as an editor is. -->
                                <ThemeVariantScope RequestedThemeVariant="Dark">
                                    <Border Background="#FF0E1014" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" CornerRadius="10" ClipToBounds="True">
                                      <Panel>
                                        <ScrollViewer HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Disabled">
                                            <Panel Margin="18,16">
                                                <TextBlock x:Name="Code" FontFamily="{DynamicResource Overlay.MonoFont}" FontSize="13" LineHeight="21" />
                                                <TextBox x:Name="Xaml"
                                                         Theme="{StaticResource Bare}"
                                                         AcceptsReturn="True"
                                                         AcceptsTab="True"
                                                         TextWrapping="NoWrap"
                                                         FontFamily="{DynamicResource Overlay.MonoFont}"
                                                         FontSize="13"
                                                         LineHeight="21" />
                                            </Panel>
                                        </ScrollViewer>
                                        <Button x:Name="CopyCode" Content="Copy" FontSize="12" Padding="9,3" Margin="8" HorizontalAlignment="Right" VerticalAlignment="Top" />
                                      </Panel>
                                    </Border>
                                </ThemeVariantScope>
                                <TextBlock x:Name="Problem" Foreground="{DynamicResource Overlay.Danger}" TextWrapping="Wrap" IsVisible="False" />
                                <TextBlock Theme="{DynamicResource Overlay.Hint}" TextWrapping="Wrap" Text="Change it, and the story is drawn anew." />
                                <StackPanel x:Name="RulesView" Margin="0,10,0,0" Spacing="12">
                                    <TextBlock Text="RULES" FontSize="12" FontWeight="SemiBold" LetterSpacing="1.6" Foreground="{DynamicResource Overlay.TextMuted}" />
                                    <StackPanel x:Name="Rules" Spacing="9" />
                                </StackPanel>
                            </StackPanel>
                        </ScrollViewer>
                        <ScrollViewer x:Name="NotesView" IsVisible="False">
                            <TextBlock x:Name="Notes" Margin="22,20" FontSize="14" TextWrapping="Wrap" LineHeight="22" />
                        </ScrollViewer>
                        <ScrollViewer x:Name="TokensView" IsVisible="False">
                            <StackPanel x:Name="Tokens" Margin="20" Spacing="8" />
                        </ScrollViewer>
                    </Panel>
                </DockPanel>
            </Border>
        </Grid>
        """;

    /// <summary>A heading of the list at the left, with how many components it has.</summary>
    public const string TreeHeading = """
        <DockPanel Margin="12,24,12,8">
            <TextBlock x:Name="Count" DockPanel.Dock="Right" FontFamily="{DynamicResource Overlay.MonoFont}" FontSize="11.5" Foreground="{DynamicResource Overlay.TextMuted}" />
            <TextBlock x:Name="Title" FontSize="12" FontWeight="SemiBold" LetterSpacing="1.6" Foreground="{DynamicResource Overlay.TextMuted}" />
        </DockPanel>
        """;

    /// <summary>A box of the page in the middle: a line that says what it holds, and below it what it shows.</summary>
    public const string Box = """
        <Border BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" CornerRadius="10" ClipToBounds="True">
            <DockPanel>
                <Border DockPanel.Dock="Top" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="0,0,0,1" Padding="16,10">
                    <TextBlock x:Name="Title" FontSize="13" />
                </Border>
                <StackPanel x:Name="Body" />
            </DockPanel>
        </Border>
        """;

    /// <summary>What a box shows in one look: the surface of that look, with dots.</summary>
    public const string Stage = """
        <ThemeVariantScope>
            <Border Background="{DynamicResource Overlay.SurfaceSolid}">
                <Border x:Name="Dots" Padding="26,22">
                    <ScrollViewer HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Disabled">
                        <ContentControl x:Name="Shown" HorizontalAlignment="Left" />
                    </ScrollViewer>
                </Border>
            </Border>
        </ThemeVariantScope>
        """;

    /// <summary>What a card of an overview holds: the component on dots, and below it its name, what it is for and its key.</summary>
    public const string CardContent = """
        <StackPanel Width="300">
            <Border x:Name="Dots" Height="120" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="0,0,0,1">
                <!-- What is larger than the card is shown smaller, whole; what fits keeps its size. -->
                <Viewbox Stretch="Uniform" StretchDirection="DownOnly" Margin="10">
                    <ContentControl x:Name="Shown" HorizontalAlignment="Center" VerticalAlignment="Center" IsHitTestVisible="False" />
                </Viewbox>
            </Border>
            <StackPanel Margin="14,12,14,14" Spacing="5">
                <TextBlock x:Name="Name" FontSize="14" FontWeight="SemiBold" />
                <TextBlock x:Name="Summary" FontSize="12.5" TextWrapping="Wrap" MaxHeight="54" TextTrimming="CharacterEllipsis" Foreground="{DynamicResource Overlay.TextMuted}" />
                <TextBlock x:Name="Key" FontFamily="{DynamicResource Overlay.MonoFont}" FontSize="11" Foreground="{DynamicResource Overlay.TextMuted}" />
            </StackPanel>
        </StackPanel>
        """;

    /// <summary>A key of the theme, and what it is in the dark and in the light look.</summary>
    public const string Token = """
        <Border BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" CornerRadius="8" Padding="12,10">
            <StackPanel Spacing="6">
                <TextBlock x:Name="Key" FontFamily="{DynamicResource Overlay.MonoFont}" FontSize="12.5" FontWeight="SemiBold" />
                <StackPanel x:Name="Values" Spacing="4" />
            </StackPanel>
        </Border>
        """;

    /// <summary>A rule for using a component, as a point of a list.</summary>
    public const string Rule = """
        <DockPanel>
            <TextBlock DockPanel.Dock="Left" Text="•" FontSize="14" Margin="4,0,10,0" Foreground="{DynamicResource Overlay.TextMuted}" />
            <TextBlock x:Name="Text" FontSize="14" TextWrapping="Wrap" LineHeight="21" />
        </DockPanel>
        """;

    public const string TokenValue = """
        <StackPanel Orientation="Horizontal" Spacing="8">
            <Border x:Name="Swatch" Width="13" Height="13" CornerRadius="3" BorderBrush="{DynamicResource Overlay.Border}" BorderThickness="1" VerticalAlignment="Center" />
            <TextBlock x:Name="Value" FontFamily="{DynamicResource Overlay.MonoFont}" FontSize="11.5" Foreground="{DynamicResource Overlay.TextMuted}" VerticalAlignment="Center" />
        </StackPanel>
        """;
}

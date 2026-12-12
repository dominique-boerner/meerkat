using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Styling;
using Meerkat.Abstractions.Settings;

namespace Meerkat.Views.Tests;

public class OverlayThemeTests
{
    // Every key the theme had in WPF. Views and plugins name them, so none may get lost.
    public static TheoryData<string, Type> Keys => new()
    {
        { "Overlay.Surface", typeof(IBrush) },
        { "Overlay.SurfaceSolid", typeof(IBrush) },
        { "Overlay.SurfaceRaised", typeof(IBrush) },
        { "Overlay.Hover", typeof(IBrush) },
        { "Overlay.Border", typeof(IBrush) },
        { "Overlay.Text", typeof(IBrush) },
        { "Overlay.TextMuted", typeof(IBrush) },
        { "Overlay.Accent", typeof(IBrush) },
        { "Overlay.OnAccent", typeof(IBrush) },
        { "Overlay.Success", typeof(IBrush) },
        { "Overlay.Warning", typeof(IBrush) },
        { "Overlay.WarningSurface", typeof(IBrush) },
        { "Overlay.Danger", typeof(IBrush) },
        { "Overlay.DangerSurface", typeof(IBrush) },
        { "Overlay.SuccessSurface", typeof(IBrush) },
        { "Overlay.UiFont", typeof(FontFamily) },
        { "Overlay.MonoFont", typeof(FontFamily) },
        { "Overlay.IconFont", typeof(FontFamily) },
        { "Overlay.ColumnHeader", typeof(ControlTheme) },
        { "Overlay.Hint", typeof(ControlTheme) },
        { "Overlay.SectionTitle", typeof(ControlTheme) },
        { "Overlay.FormLabel", typeof(ControlTheme) },
        { "Overlay.Button", typeof(ControlTheme) },
        { "Overlay.PrimaryButton", typeof(ControlTheme) },
        { "Overlay.IconButton", typeof(ControlTheme) },
        { "Overlay.Chip", typeof(ControlTheme) },
        { "Overlay.Segment", typeof(ControlTheme) },
        { "Overlay.ScrollThumb", typeof(ControlTheme) },
        { "Overlay.TransparentRepeatButton", typeof(ControlTheme) },
        { "Overlay.SliderFill", typeof(ControlTheme) },
        { "Overlay.Meter", typeof(ControlTheme) },
        { "Overlay.Info", typeof(ControlTheme) },

        // What a page of the settings is built from, in the contracts since 2.6.
        { "Overlay.CardSurface", typeof(IBrush) },
        { "Overlay.FieldSurface", typeof(IBrush) },
        { "Overlay.SwitchOff", typeof(IBrush) },
        { "Overlay.SwitchKnob", typeof(IBrush) },
        { "Overlay.Switch", typeof(ControlTheme) },
        { "Overlay.LinkButton", typeof(ControlTheme) },
        { "Overlay.Fold", typeof(ControlTheme) },
        { "Overlay.Card", typeof(ControlTheme) },
        { "Overlay.SettingsCard", typeof(ControlTheme) },
    };

    [Theory]
    [MemberData(nameof(Keys))]
    public Task Theme_HasEveryKeyViewsName(string key, Type type) => Headless.Run(() =>
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var value), $"The theme has no {key}.");
        Assert.IsAssignableFrom(type, value);
    });

    public static TheoryData<string> Colours => new(Keys.Where(key => (Type)key[1] == typeof(IBrush)).Select(key => (string)key[0]));

    // A colour the light look lacks would be taken from nowhere, and what should have it stays empty.
    [Theory]
    [MemberData(nameof(Colours))]
    public Task Theme_HasEveryColour_DarkAndLight(string key) => Headless.Run(() =>
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var dark));
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Light, out var light), $"The light look has no {key}.");
        Assert.NotEqual(((ISolidColorBrush)dark!).Color, ((ISolidColorBrush)light!).Color);
    });

    [Fact]
    public Task Text_CanBeReadOnItsSurface_InBothLooks() => Headless.Run(() =>
    {
        foreach (var look in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            foreach (var text in new[] { "Overlay.Text", "Overlay.TextMuted", "Overlay.Accent", "Overlay.Danger" })
            {
                // 4.5 to 1 is what WCAG asks of text; the accent and the red are also used for it.
                Assert.True(Contrast(Colour(text, look), Colour("Overlay.SurfaceSolid", look)) >= 4.5, $"{text} on the {look} surface");
            }
        }
    });

    [Fact]
    public Task AControl_ChangesItsColours_WhenTheLookOfItsWindowChanges() => Headless.Run(() =>
    {
        var button = new Button { Content = "Plain" };
        var window = Headless.Show(button);
        var dark = ((ISolidColorBrush)button.Foreground!).Color;

        window.RequestedThemeVariant = ThemeVariant.Light;
        Headless.Settle(window);

        Assert.Equal(Colour("Overlay.Text", ThemeVariant.Light), ((ISolidColorBrush)button.Foreground!).Color);
        Assert.NotEqual(dark, ((ISolidColorBrush)button.Foreground!).Color);
        window.Close();
    });

    [Fact]
    public Task Controls_AreShownWithTheThemeWithoutAComplaint() => Headless.Run(() =>
    {
        var icon = new Button { Content = "", Theme = Theme("Overlay.IconButton") };
        var window = Headless.Show(new StackPanel
        {
            Children =
            {
                new TextBlock { Text = "HEADER", Theme = Theme("Overlay.ColumnHeader") },
                new Button { Content = "Plain" },
                new Button { Content = "Primary", Theme = Theme("Overlay.PrimaryButton") },
                icon,
                new TextBox { Text = "Text" },
                new CheckBox { Content = "Check", IsChecked = true },
                new ComboBox { ItemsSource = new[] { "One", "Two" }, SelectedIndex = 0 },
                new Slider { Value = 40 },
                new ProgressBar { Value = 40, Theme = Theme("Overlay.Meter") },
                new ScrollViewer { Height = 40, Content = new Border { Height = 400 } },
            },
        });

        // The template of the theme was applied, and laid out to a size.
        Assert.True(icon.Bounds.Width > 0);
        Assert.Equal(Application.Current!.FindResource("Overlay.IconFont"), icon.FontFamily);
        window.Close();
    });

    [Fact]
    public Task ASettingsCard_HoldsRows_AndTheLineOfItsFirstRowLiesOnItsEdge() => Headless.Run(() =>
    {
        var toggle = new ToggleButton { Theme = Theme("Overlay.Switch") };
        var first = new SettingRow { Title = "Watch the build", Hint = "Asks the server once a minute.", Content = toggle };
        var second = new SettingRow { Title = "Server", IsChanged = true, Content = new Button { Content = "Sign in", Theme = Theme("Overlay.LinkButton") } };
        var card = new Border { Theme = Theme("Overlay.SettingsCard"), Child = new StackPanel { Children = { first, second } } };
        var window = Headless.Show(card);

        // Every row draws a line above itself; the one of the first row is where the card draws its edge.
        Assert.Equal(0, first.TranslatePoint(default, card)!.Value.Y);
        Assert.True(second.TranslatePoint(default, card)!.Value.Y > first.Bounds.Height - 1);

        // A row says its title and what it does, and only the one that was changed is marked.
        Assert.Equal(["Watch the build", "Asks the server once a minute."], first.Visible<TextBlock>().Select(text => text.Text));
        Assert.Empty(first.Visible<Ellipse>());
        Assert.Single(second.Visible<Ellipse>());

        // What sets it stands at the right, and the switch goes to its other end when it is pressed.
        Assert.True(toggle.TranslatePoint(default, first)!.Value.X > first.Bounds.Width / 2);
        var knob = toggle.All<Border>().Single(border => border.Name == "Knob");
        Assert.Equal(3, knob.Margin.Left);
        window.Click(toggle);
        Headless.Settle(window);
        Assert.True(toggle.IsChecked);
        Assert.Equal(19, knob.Margin.Left);
        window.Close();
    });

    [Fact]
    public Task AFold_AndACard_AreShownWithTheThemeWithoutAComplaint() => Headless.Run(() =>
    {
        var fold = new ToggleButton { Content = "Advanced settings", Theme = Theme("Overlay.Fold") };
        var card = new Border { Theme = Theme("Overlay.Card"), Child = new TextBlock { Text = "In a card" } };
        var window = Headless.Show(new StackPanel { Children = { fold, card } });

        Assert.True(fold.Bounds.Height > 0);
        Assert.Equal(new Thickness(14, 12), card.Padding);
        Assert.Equal(Colour("Overlay.CardSurface", ThemeVariant.Dark), ((ISolidColorBrush)card.Background!).Color);
        window.Close();
    });

    private static ControlTheme Theme(string key) => (ControlTheme)Application.Current!.FindResource(key)!;

    private static Color Colour(string key, ThemeVariant look)
    {
        Assert.True(Application.Current!.TryGetResource(key, look, out var value));
        return ((ISolidColorBrush)value!).Color;
    }

    private static double Contrast(Color one, Color other)
    {
        var (lighter, darker) = (Math.Max(Luminance(one), Luminance(other)), Math.Min(Luminance(one), Luminance(other)));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(Color colour)
    {
        static double Linear(byte part)
        {
            var value = part / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));
    }
}

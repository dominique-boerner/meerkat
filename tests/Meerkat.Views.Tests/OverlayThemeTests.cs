using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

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
    };

    [Theory]
    [MemberData(nameof(Keys))]
    public Task Theme_HasEveryKeyViewsName(string key, Type type) => Headless.Run(() =>
    {
        Assert.True(Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var value), $"The theme has no {key}.");
        Assert.IsAssignableFrom(type, value);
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

    private static ControlTheme Theme(string key) => (ControlTheme)Application.Current!.FindResource(key)!;
}

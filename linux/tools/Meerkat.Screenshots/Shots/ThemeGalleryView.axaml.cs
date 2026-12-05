using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Meerkat.Screenshots.Shots;

internal enum DemoState
{
    Stopped,
    Running,
    Restarting,
    Crashed,
}

internal sealed record DemoRow(string Name, DemoState State, bool IsExpanded = false, string? Note = null);

internal sealed partial class ThemeGalleryView : UserControl
{
    private static readonly string[] BrushNames =
    [
        "Surface", "SurfaceSolid", "SurfaceRaised", "Hover", "Border", "Text", "TextMuted",
        "Accent", "OnAccent", "Success", "Warning", "WarningSurface", "Danger", "DangerSurface",
    ];

    public ThemeGalleryView()
    {
        InitializeComponent();
        foreach (var name in BrushNames)
        {
            var swatch = new Border { Width = 40, Height = 18, BorderThickness = new Thickness(1) };
            swatch.Bind(Border.BackgroundProperty, swatch.GetResourceObservable($"Overlay.{name}"));
            swatch.BorderBrush = Brush.Parse("#40FFFFFF");
            ToolTip.SetTip(swatch, name);
            Brushes.Children.Add(new StackPanel
            {
                Width = 82,
                Children = { swatch, new TextBlock { Text = name, FontSize = 9.5 } },
            });
        }

        Rows.ItemsSource = new[]
        {
            new DemoRow("running", DemoState.Running, IsExpanded: true),
            new DemoRow("restarting", DemoState.Restarting, Note: "3 times"),
            new DemoRow("crashed", DemoState.Crashed, Note: "exit code 1"),
            new DemoRow("stopped", DemoState.Stopped),
        };
    }
}

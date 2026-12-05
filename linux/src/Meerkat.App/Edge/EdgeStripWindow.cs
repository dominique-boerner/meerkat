using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Media;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;

namespace Meerkat.App.Edge;

/// <summary>
/// A window a few pixels wide at the edge of the screen that cannot be seen and only notices the pointer.
/// It has no say about the keyboard: like the status bar it never takes the focus.
/// </summary>
internal sealed class EdgeStripWindow : Window
{
    private readonly IWindowSystem _windowSystem;
    private PixelRect _bounds;

    public EdgeStripWindow(IWindowSystem windowSystem)
    {
        _windowSystem = windowSystem;
        Title = "Meerkat";
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];

        // All but invisible; a window without any paint would not take the pointer everywhere.
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Focusable = false;
        MinWidth = 0;
        MinHeight = 0;
        UseLayoutRounding = false;
        X11Properties.SetNetWmWindowType(this, X11NetWmWindowType.Dock);
        ScalingChanged += (_, _) => Apply();
    }

    public void Place(PixelRect bounds)
    {
        _bounds = bounds;
        Apply();
    }

    public void Reveal()
    {
        _windowSystem.Configure(this, OverlayWindowKind.StatusBar);
        Apply();
        Show();
        _windowSystem.Configure(this, OverlayWindowKind.StatusBar);

        // The window manager may have placed the window itself when it appeared.
        Apply();
    }

    private void Apply()
    {
        Width = ScreenGeometry.ExactUnits(_bounds.Width, RenderScaling);
        Height = ScreenGeometry.ExactUnits(_bounds.Height, RenderScaling);
        Position = _bounds.Position;
    }
}

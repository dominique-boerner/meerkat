using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Media;
using Meerkat.Abstractions;
using Meerkat.App.Animation;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;

namespace Meerkat.App.Edge;

/// <summary>The button that appears at the edge of the screen. It takes clicks but never the keyboard.</summary>
internal sealed partial class EdgeButtonWindow : Window
{
    private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(120);

    private readonly IWindowSystem _windowSystem;
    private readonly TranslateTransform _slide = new();
    private readonly Tween _tween = new();
    private PixelRect _bounds;

    // For the previewer and the screenshot tool.
    public EdgeButtonWindow()
        : this(NoWindowSystem.Instance)
    {
    }

    public EdgeButtonWindow(IWindowSystem windowSystem)
    {
        _windowSystem = windowSystem;
        InitializeComponent();
        UseLayoutRounding = false;
        Root.UseLayoutRounding = true;
        Root.RenderTransform = _slide;
        X11Properties.SetNetWmWindowType(this, X11NetWmWindowType.Dock);
        ScalingChanged += (_, _) => Apply();
    }

    /// <summary>Where the button is meant to be, in pixels of the screen.</summary>
    public PixelRect Target => _bounds;

    public double FaceOpacity
    {
        get => Face.Opacity;
        set => Face.Opacity = value;
    }

    public void SetAttention(EdgeAttention attention)
    {
        Dot.Classes.Set("warning", attention.Severity == WidgetSeverity.Warning);
        Dot.Classes.Set("error", attention.Severity == WidgetSeverity.Error);
        Dot.Classes.Set("known", attention.IsKnown);
    }

    public void Place(PixelRect bounds)
    {
        _bounds = bounds;
        Apply();
    }

    /// <summary>Shows the button, sliding it out of the edge.</summary>
    public void Reveal()
    {
        _slide.X = EdgeGeometry.ButtonSize;
        _windowSystem.Configure(this, OverlayWindowKind.StatusBar);
        Apply();
        Show();
        _windowSystem.Configure(this, OverlayWindowKind.StatusBar);
        Apply();
        _tween.Start(SlideDuration, progress => _slide.X = EdgeGeometry.ButtonSize * Math.Pow(1 - progress, 3));
    }

    public void Conceal()
    {
        _tween.Stop();
        Hide();
    }

    private void Apply()
    {
        if (_bounds.Width == 0)
        {
            return;
        }

        Width = ScreenGeometry.ExactUnits(_bounds.Width, RenderScaling);
        Height = ScreenGeometry.ExactUnits(_bounds.Height, RenderScaling);
        Position = _bounds.Position;
    }
}

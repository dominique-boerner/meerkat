using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Meerkat.App.Overlay;

/// <summary>
/// The meerkat of the logo, drawn so that it can move: ducked with its eye shut while the status bar
/// rests, standing up with its eye open while the panel is open.
/// </summary>
public sealed class MeerkatLogo : Control
{
    /// <summary>From 0, ducked, to 1, standing up; a little more while it stretches on getting up.</summary>
    public static readonly StyledProperty<double> RaisedProperty = AvaloniaProperty.Register<MeerkatLogo, double>(nameof(Raised));

    /// <summary>True draws it in grey, for a bar that watches nothing.</summary>
    public static readonly StyledProperty<bool> IsMutedProperty = AvaloniaProperty.Register<MeerkatLogo, bool>(nameof(IsMuted));

    // The drawing of assets/logo/meerkat-color-small.svg, in its square of 100 units.
    private const double DrawingSize = 100;
    private const double StrokeWidth = 7;
    private const double Ground = 78;
    private const double DuckedHeight = 0.72;
    private const double EyeRadius = 6;

    // Beyond this the head would leave the drawing.
    private const double MostRaised = 1.2;

    private static readonly Geometry Ring = Geometry.Parse("M70 29.75 A33 33 0 1 1 38 25.26");
    private static readonly Geometry Body = Geometry.Parse(
        "M42 78 C38 62 40 44 44 28 C45 16 50 8 57 8 C63 8 67 11 70 14 L77 17 C79 18 78 21 75 21 C69 21 63 21 60 23 C58 27 58 34 61 40 C63 44 66 46 69 46");
    private static readonly Geometry Belly = Geometry.Parse("M62 52 C66 60 66 70 60 78");
    private static readonly Point Eye = new(64.5, 16.2);

    // The sand of the animal and the blue of its eye, and a step darker for the light look, where the
    // bright ones would not stand out against white.
    private static readonly IPen Stroke = Pen("#d9a35f");
    private static readonly IBrush EyeFill = new SolidColorBrush(Color.Parse("#7cc4ff")).ToImmutable();
    private static readonly IPen LightStroke = Pen("#b7791f");
    private static readonly IBrush LightEyeFill = new SolidColorBrush(Color.Parse("#2563eb")).ToImmutable();

    static MeerkatLogo()
    {
        AffectsRender<MeerkatLogo>(RaisedProperty, IsMutedProperty);
    }

    public MeerkatLogo()
    {
        // The look of the window may change while the logo is shown.
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public double Raised
    {
        get => GetValue(RaisedProperty);
        set => SetValue(RaisedProperty, value);
    }

    public bool IsMuted
    {
        get => GetValue(IsMutedProperty);
        set => SetValue(IsMutedProperty, value);
    }

    private static IPen Pen(string colour) =>
        new Pen(new SolidColorBrush(Color.Parse(colour)), StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round).ToImmutable();


    public override void Render(DrawingContext context)
    {
        var raised = Math.Clamp(Raised, 0, MostRaised);
        var isLight = ActualThemeVariant == ThemeVariant.Light;
        var (stroke, eye) = isLight ? (LightStroke, LightEyeFill) : (Stroke, EyeFill);

        // Muted, it takes the grey of the theme and holds back, as the text beside it does.
        using var faint = context.PushOpacity(IsMuted ? 0.6 : 1);
        if (IsMuted && this.TryFindResource("Overlay.TextMuted", ActualThemeVariant, out var found) && found is IBrush grey)
        {
            stroke = new Pen(grey, StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            eye = grey;
        }

        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / DrawingSize, Bounds.Height / DrawingSize));
        context.DrawGeometry(null, stroke, Ring);

        // Ducking keeps the feet on the ground: the animal gets lower, it does not sink.
        var height = DuckedHeight + ((1 - DuckedHeight) * raised);
        using var pose = context.PushTransform(new Matrix(1, 0, 0, height, 0, Ground * (1 - height)));
        context.DrawGeometry(null, stroke, Body);
        context.DrawGeometry(null, stroke, Belly);
        if (raised > 0)
        {
            var open = EyeRadius * Math.Min(1, raised);
            context.DrawEllipse(eye, null, Eye, open, open);
        }
    }
}

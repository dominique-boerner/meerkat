using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Meerkat.Widgets.Server.Views;

/// <summary>Draws a series of values between 0 and <see cref="Maximum"/> as a line, oldest on the left.</summary>
public sealed class Sparkline : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty =
        AvaloniaProperty.Register<Sparkline, IReadOnlyList<double>?>(nameof(Values));

    public static readonly StyledProperty<IBrush> StrokeProperty =
        AvaloniaProperty.Register<Sparkline, IBrush>(nameof(Stroke), Brushes.Gray);

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<Sparkline, double>(nameof(Maximum), 100d);

    private const double StrokeThickness = 1.5;

    static Sparkline() => AffectsRender<Sparkline>(ValuesProperty, StrokeProperty, MaximumProperty);

    public IReadOnlyList<double>? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IBrush Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var values = Values;
        var size = Bounds.Size;
        if (values is null || values.Count < 2 || size.Width <= 0 || size.Height <= 0 || Maximum <= 0)
        {
            return;
        }

        // Inset by the line width so peaks at 0 and at the maximum are not clipped.
        var height = size.Height - StrokeThickness;
        var step = size.Width / (values.Count - 1);
        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            for (var index = 0; index < values.Count; index++)
            {
                var point = new Point(
                    index * step,
                    (StrokeThickness / 2) + (height * (1 - Math.Clamp(values[index] / Maximum, 0, 1))));
                if (index == 0)
                {
                    figure.BeginFigure(point, isFilled: false);
                }
                else
                {
                    figure.LineTo(point);
                }
            }

            figure.EndFigure(isClosed: false);
        }

        context.DrawGeometry(null, new Pen(Stroke, StrokeThickness, lineJoin: PenLineJoin.Round), geometry);
    }
}

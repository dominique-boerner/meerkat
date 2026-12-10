using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Layout;
using Avalonia.Media;

namespace Meerkat.Abstractions.Accounts;

/// <summary>The small sign of a kind of account: a key, a person, a card or a sheet. It is drawn in the colour of the text around it.</summary>
public sealed class AccountKindIcon : UserControl
{
    public static readonly StyledProperty<AccountKind> KindProperty =
        AvaloniaProperty.Register<AccountKindIcon, AccountKind>(nameof(Kind));

    private readonly Path _path = new()
    {
        Width = 16,
        Height = 16,
        StrokeThickness = 1.2,
        StrokeLineCap = PenLineCap.Round,
        StrokeJoin = PenLineJoin.Round,
    };

    public AccountKindIcon()
    {
        Width = 16;
        Height = 16;
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
        _path.Bind(Shape.StrokeProperty, this.GetObservable(ForegroundProperty));
        Content = _path;
        Draw();
    }

    /// <summary>The kind whose sign is shown.</summary>
    public AccountKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty)
        {
            Draw();
        }
    }

    private void Draw() => _path.Data = Geometry.Parse(Kind switch
    {
        AccountKind.UsernameAndPassword => "M10.5,5.5 A2.5,2.5 0 1 1 5.5,5.5 A2.5,2.5 0 1 1 10.5,5.5 M3,13.5 C3,10 13,10 13,13.5",
        AccountKind.IdAndSecret => "M2.5,4.5 H13.5 V11.5 H2.5 Z M5,7 H8 M5,9 H11",
        AccountKind.KeyFile => "M4.5,2.5 H9.5 L12.5,5.5 V13.5 H4.5 Z M9.5,2.5 V5.5 H12.5",
        _ => "M8,11 A3,3 0 1 1 2,11 A3,3 0 1 1 8,11 M7.1,8.9 L13,3 M11,5 L13,7 M9.2,6.8 L10.7,8.3",
    });
}

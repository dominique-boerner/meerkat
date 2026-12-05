using Avalonia.Controls;
using Avalonia.Data.Converters;
using Meerkat.Widgets.Server.ViewModels;

namespace Meerkat.Widgets.Server.Views;

public partial class ServerWidgetView : UserControl
{
    // A binding to Services.Count would not do here: the list is only known by its interface, which has the
    // count on a base interface where a reflection binding does not look.
    public static IValueConverter HasUnits { get; } =
        new FuncValueConverter<IReadOnlyList<ServiceChipViewModel>?, bool>(units => units is { Count: > 0 });

    public ServerWidgetView()
    {
        InitializeComponent();
    }
}

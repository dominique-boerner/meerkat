using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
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

    // A machine with nothing to choose has no menu, rather than an empty box. Handled here, before the context menu
    // of the card hears of the request: its XAML names this handler first.
    private void OnMenuRequested(object? sender, ContextRequestedEventArgs e) =>
        e.Handled = sender is Control { DataContext: HostViewModel { Menu.Count: 0 } };
}

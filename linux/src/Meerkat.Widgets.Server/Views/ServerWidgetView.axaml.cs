using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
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
        AddHandler(Button.ClickEvent, OnClick);
    }

    // The buttons "⋯" open the menu their card has for the right click, below themselves instead of at the pointer.
    private static void OnClick(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Button button || !button.Classes.Contains("more")
            || button.GetVisualAncestors().OfType<Border>().FirstOrDefault(border => border.Classes.Contains("host")) is not { ContextMenu: { } menu } card)
        {
            return;
        }

        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.BottomEdgeAlignedRight;
        menu.Closed += Restore;
        menu.Open(card);

        // The next right click opens it at the pointer again.
        void Restore(object? closed, RoutedEventArgs args)
        {
            menu.Closed -= Restore;
            menu.PlacementTarget = null;
            menu.Placement = PlacementMode.Pointer;
        }
    }

    // A machine with nothing to choose has no menu, rather than an empty box. Handled here, before the context menu
    // of the card hears of the request: its XAML names this handler first.
    private void OnMenuRequested(object? sender, ContextRequestedEventArgs e) =>
        e.Handled = sender is Control { DataContext: HostViewModel { Menu.Count: 0 } };
}

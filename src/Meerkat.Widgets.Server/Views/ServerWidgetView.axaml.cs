using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

    /// <summary>A right click on the card of a machine opens the same menu as its button.</summary>
    private void OnHostContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Control { DataContext: HostViewModel host } && DataContext is ServerWidgetViewModel viewModel)
        {
            viewModel.OpenMenuCommand.Execute(host);
            e.Handled = true;
        }
    }

    // The menu takes the keyboard, so that Esc closes it and the field to filter choices can be typed into.
    private void OnMenuOpened(object? sender, EventArgs e) => (sender as Popup)?.Child?.Focus();

    private void OnMenuKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && sender is Control { DataContext: MachineMenuViewModel menu })
        {
            menu.CloseCommand.Execute(null);
            e.Handled = true;
        }
    }
}

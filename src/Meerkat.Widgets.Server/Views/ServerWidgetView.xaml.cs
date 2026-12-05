using System.Windows;
using System.Windows.Controls;
using Meerkat.Widgets.Server.ViewModels;

namespace Meerkat.Widgets.Server.Views;

public partial class ServerWidgetView : UserControl
{
    public ServerWidgetView()
    {
        InitializeComponent();
    }

    // A machine with nothing to choose has no menu, rather than an empty box.
    private void OnMenuOpening(object sender, ContextMenuEventArgs e) =>
        e.Handled = sender is FrameworkElement { DataContext: HostViewModel { Menu.Count: 0 } };
}

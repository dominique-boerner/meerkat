using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Meerkat.App.SettingsUi;

public partial class WidgetOptionsView : UserControl
{
    public WidgetOptionsView() => InitializeComponent();

    // What was typed is handed to the widget when the field is left, as there is no button to save.
    private void OnTextLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: TextRowViewModel row })
        {
            row.CommitCommand.Execute(null);
        }
    }
}

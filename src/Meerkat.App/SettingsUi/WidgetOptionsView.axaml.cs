using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Meerkat.App.SettingsUi;

public partial class WidgetOptionsView : UserControl
{
    public WidgetOptionsView()
    {
        InitializeComponent();

        // An action that still runs when the page goes away is told to stop: nobody is there to read its answer.
        DetachedFromVisualTree += (_, _) => (DataContext as WidgetOptionsViewModel)?.Close();
    }

    // What was typed is handed to the widget when the field is left, as there is no button to save.
    private void OnTextLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: TextRowViewModel row })
        {
            row.CommitCommand.Execute(null);
        }
    }
}

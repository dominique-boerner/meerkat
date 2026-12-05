using Avalonia.Controls;

namespace Meerkat.Widgets.Docker.Views;

public sealed partial class DockerWidgetView : UserControl
{
    private const int LogRow = 2;
    private static readonly GridLength OpenLogHeight = new(1.4, GridUnitType.Star);

    public DockerWidgetView()
    {
        InitializeComponent();

        // A row of a grid takes no styles, so what Windows does with a trigger is done here.
        LogArea.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                UpdateLogRow();
            }
        };
        UpdateLogRow();
    }

    private void UpdateLogRow() =>
        Layout.RowDefinitions[LogRow].Height = LogArea.IsVisible ? OpenLogHeight : new GridLength(0);
}

using Avalonia.Controls;
using Meerkat.Widgets.Docker.ViewModels;

namespace Meerkat.Widgets.Docker.Views;

public sealed partial class LogPanelView : UserControl
{
    public LogPanelView()
    {
        InitializeComponent();
        LogList.AddHandler(ScrollViewer.ScrollChangedEvent, OnScrollChanged);
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scrollViewer || DataContext is not LogPanelViewModel viewModel)
        {
            return;
        }

        if (e.ExtentDelta.Y == 0)
        {
            // The user scrolled (or the panel was resized): follow only while the end is in view.
            viewModel.IsFollowing = scrollViewer.Offset.Y >= scrollViewer.Extent.Height - scrollViewer.Viewport.Height - 1;
        }
        else if (viewModel.IsFollowing)
        {
            scrollViewer.ScrollToEnd();
        }
    }
}

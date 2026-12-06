using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Meerkat.Widgets.Git.ViewModels;

namespace Meerkat.Widgets.Git.Views;

public partial class GitWidgetView : UserControl
{
    public GitWidgetView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ProvideClipboard();
    }

    // The clipboard belongs to the window the view is shown in, so the widget copies through its view.
    private void ProvideClipboard()
    {
        if (DataContext is GitWidgetViewModel viewModel)
        {
            viewModel.CopyText = text => TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard
                ? clipboard.SetTextAsync(text)
                : throw new InvalidOperationException("the clipboard is not available");
        }
    }

    /// <summary>A click on a row opens it in the browser; one on a button of the row is that button's.</summary>
    private void OnRowTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: IGitRow row }
            || DataContext is not GitWidgetViewModel viewModel
            || (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }

        viewModel.OpenUrlCommand.Execute(row.WebUrl);
        e.Handled = true;
    }

    /// <summary>A right click on a row opens the same menu as its button.</summary>
    private void OnRowContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is Control { DataContext: IGitRow row } && DataContext is GitWidgetViewModel viewModel)
        {
            viewModel.OpenMenuCommand.Execute(row);
            e.Handled = true;
        }
    }

    // The menu takes the keyboard, so that Esc closes it.
    private void OnMenuOpened(object? sender, EventArgs e) =>
        ((sender as Popup)?.Child as Visual)?.FindDescendantOfType<Border>()?.Focus();

    private void OnMenuKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && sender is Control { DataContext: GitRowMenuViewModel menu })
        {
            menu.CloseCommand.Execute(null);
            e.Handled = true;
        }
    }
}

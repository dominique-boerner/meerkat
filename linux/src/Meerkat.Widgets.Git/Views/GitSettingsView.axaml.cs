using Avalonia.Controls;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Widgets.Git.Views;

public partial class GitSettingsView : UserControl
{
    public GitSettingsView()
    {
        InitializeComponent();
    }

    // As on Windows, the token is not bound: it only travels from the box to the page, never back into it.
    private void OnTokenChanged(object? sender, TextChangedEventArgs e)
    {
        if (DataContext is GitSettingsPageViewModel viewModel)
        {
            viewModel.Token = TokenBox.Text ?? string.Empty;
        }
    }
}

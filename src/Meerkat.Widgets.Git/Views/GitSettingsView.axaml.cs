using System.ComponentModel;
using Avalonia.Controls;
using Meerkat.Widgets.Git.Settings;

namespace Meerkat.Widgets.Git.Views;

public partial class GitSettingsView : UserControl
{
    private GitSettingsPageViewModel? _viewModel;

    public GitSettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as GitSettingsPageViewModel);
    }

    // As on Windows, the token is not bound: it only travels from the box to the page, never back into it.
    private void OnTokenChanged(object? sender, TextChangedEventArgs e)
    {
        if (DataContext is GitSettingsPageViewModel viewModel)
        {
            viewModel.Token = TokenBox.Text ?? string.Empty;
        }
    }

    // The client secret of Cloudflare Access travels the same way.
    private void OnCloudflareSecretChanged(object? sender, TextChangedEventArgs e)
    {
        if (DataContext is GitSettingsPageViewModel viewModel)
        {
            viewModel.CloudflareSecret = CloudflareSecretBox.Text ?? string.Empty;
        }
    }

    private void Follow(GitSettingsPageViewModel? viewModel)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }

        _viewModel = viewModel;
        if (viewModel is null)
        {
            return;
        }

        viewModel.PropertyChanged += OnViewModelChanged;

        // Closed unless the connection uses it.
        CloudflareToggle.IsChecked = viewModel.CloudflareClientId.Length > 0 || viewModel.HasStoredCloudflareSecret;
    }

    // The page empties the secret once it is stored or the server URL changed; the box has to follow, or it
    // would keep showing a secret that no longer counts.
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GitSettingsPageViewModel.CloudflareSecret)
            && _viewModel is { CloudflareSecret.Length: 0 }
            && !string.IsNullOrEmpty(CloudflareSecretBox.Text))
        {
            CloudflareSecretBox.Text = string.Empty;
        }
    }
}

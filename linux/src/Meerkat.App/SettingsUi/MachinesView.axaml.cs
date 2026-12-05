using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Meerkat.App.SettingsUi;

public partial class MachinesView : UserControl
{
    private MachinesPageViewModel? _viewModel;

    public MachinesView()
    {
        InitializeComponent();

        // The box is not bound, on purpose: its content should not sit in a property longer than needed.
        PasswordInput.TextChanged += OnPasswordChanged;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = null;
        PasswordInput.Clear();
        _viewModel = DataContext as MachinesPageViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The view model clears the password when the form is opened or a machine was stored.
        if (e.PropertyName == nameof(MachinesPageViewModel.Password) && _viewModel is { Password.Length: 0 })
        {
            PasswordInput.Clear();
        }
    }

    private void OnPasswordChanged(object? sender, TextChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.Password = PasswordInput.Text ?? string.Empty;
        }
    }

    private async void OnBrowseKeyFile(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not { } viewModel || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        // The dialog is a window of the desktop and would lie below a window that is kept above all others.
        var window = topLevel as Window;
        var wasTopmost = window?.Topmost ?? false;
        if (window is not null)
        {
            window.Topmost = false;
        }

        try
        {
            // Keys normally live in ~/.ssh and have no file extension, so all files are listed.
            var sshDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select the private key",
                SuggestedStartLocation = await topLevel.StorageProvider.TryGetFolderFromPathAsync(sshDirectory),
            });

            if (files.Count > 0 && files[0].TryGetLocalPath() is { } selected)
            {
                viewModel.KeyFile = PrivateKeyOf(selected);
            }
        }
        catch (Exception exception)
        {
            viewModel.IsFormError = true;
            viewModel.FormStatus = $"The file could not be chosen: {exception.Message}";
        }
        finally
        {
            if (window is not null)
            {
                window.Topmost = wasTopmost;
            }
        }
    }

    // Picking the public half is an easy mistake; the private key has the same name without ".pub".
    internal static string PrivateKeyOf(string selected) =>
        selected.EndsWith(".pub", StringComparison.OrdinalIgnoreCase) && File.Exists(selected[..^4])
            ? selected[..^4]
            : selected;
}

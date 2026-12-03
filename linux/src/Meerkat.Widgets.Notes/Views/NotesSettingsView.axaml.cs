using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Meerkat.Widgets.Notes.Settings;

namespace Meerkat.Widgets.Notes.Views;

public partial class NotesSettingsView : UserControl
{
    public NotesSettingsView()
    {
        InitializeComponent();
    }

    private async void OnBrowseClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not NotesSettingsPageViewModel viewModel || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var options = new FolderPickerOpenOptions { Title = "Choose the folder for your notes" };
        if (Directory.Exists(viewModel.Directory))
        {
            options.SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(viewModel.Directory);
        }

        var chosen = await storage.OpenFolderPickerAsync(options);
        if (chosen.Count > 0 && chosen[0].TryGetLocalPath() is { } path)
        {
            viewModel.Directory = path;
        }
    }
}

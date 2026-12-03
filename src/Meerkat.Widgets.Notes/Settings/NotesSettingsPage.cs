using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.Abstractions;
using Meerkat.Widgets.Notes.Views;

namespace Meerkat.Widgets.Notes.Settings;

public sealed class NotesSettingsPage(NotesSettingsSource settingsSource) : IWidgetSettingsPage
{
    public FrameworkElement CreateView()
    {
        var viewModel = new NotesSettingsPageViewModel(settingsSource.Current);
        viewModel.PropertyChanged += (_, _) => settingsSource.Update(viewModel.ToSettings(settingsSource.Current));
        return new NotesSettingsView { DataContext = viewModel };
    }
}

public sealed record CompletedTaskOption(CompletedTaskHandling Handling, string DisplayName);

public sealed partial class NotesSettingsPageViewModel : ObservableObject
{
    private readonly NotesWidgetSettings _settings;

    [ObservableProperty]
    private string _directory;

    [ObservableProperty]
    private CompletedTaskOption _selectedCompletedTasks;

    [ObservableProperty]
    private bool _pinTasks;

    public NotesSettingsPageViewModel(NotesWidgetSettings settings)
    {
        _settings = settings;
        _directory = settings.GetDirectory();
        _selectedCompletedTasks = CompletedTaskOptions.First(option => option.Handling == settings.CompletedTasks);
        _pinTasks = settings.PinTasks;
    }

    public IReadOnlyList<CompletedTaskOption> CompletedTaskOptions { get; } =
    [
        new(CompletedTaskHandling.Archive, "Move to the archive note"),
        new(CompletedTaskHandling.Delete, "Delete"),
    ];

    /// <param name="current">
    /// The settings as they are now, for what the page does not show and the widget changes on its own;
    /// without them, the settings the page was opened with.
    /// </param>
    public NotesWidgetSettings ToSettings(NotesWidgetSettings? current = null)
    {
        current ??= _settings;

        // The default folder is stored as "not set", so it keeps following the user's documents folder.
        // Only on Windows do two ways of writing the case mean the same folder.
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var isDefault = string.Equals(Directory.Trim(), new NotesWidgetSettings().GetDirectory(), comparison);
        return new NotesWidgetSettings
        {
            Directory = isDefault || string.IsNullOrWhiteSpace(Directory) ? null : Directory.Trim(),
            CompletedTasks = SelectedCompletedTasks.Handling,
            PinTasks = PinTasks,
            LastCleanupDate = current.LastCleanupDate,
            ExpandedFolders = current.ExpandedFolders,
            ListWidth = current.ListWidth,
        };
    }
}

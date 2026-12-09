using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Widgets.Notes.Views;

namespace Meerkat.Widgets.Notes.Settings;

/// <summary>
/// What can be set about the Notes widget. The folder of the notes is chosen with a dialog, so the
/// widget draws it itself in the section above the options; what happens to the tasks are options
/// the shell draws.
/// </summary>
public sealed class NotesSettingsPage(NotesSettingsSource settingsSource) : IWidgetSettings
{
    private NotesSettingsPageViewModel? _viewModel;

    public event EventHandler? Changed;

    public string Description => "Where your notes are stored and what happens to finished tasks.";

    public string OptionsTitle => "Tasks";

    public IReadOnlyList<WidgetOption> Options
    {
        get
        {
            // The options are read when the settings open: from here on the page shows what is stored now.
            var page = _viewModel = CreateViewModel();
            var defaults = new NotesWidgetSettings();

            return
            [
                new WidgetChoiceOption
                {
                    Title = "Completed tasks",
                    Hint = "On the next day they move to the archive note, or are deleted.",
                    Choices = [.. page.CompletedTaskOptions.Select(option => new WidgetChoice(option.Handling.ToString(), option.DisplayName))],
                    Default = defaults.CompletedTasks.ToString(),
                    Get = () => page.SelectedCompletedTasks.Handling.ToString(),
                    Set = id => page.SelectedCompletedTasks = page.CompletedTaskOptions.First(option => option.Handling.ToString() == id),
                },
                new WidgetToggleOption
                {
                    Title = "Tasks below the status bar",
                    Hint = "Shows the tasks of the scratchpad there. The hotkeys for a quick note and a new task are set on the Shortcuts page.",
                    Default = defaults.PinTasks,
                    Get = () => page.PinTasks,
                    Set = value => page.PinTasks = value,
                },
            ];
        }
    }

    /// <summary>The folder of the notes, which is typed or chosen with a dialog.</summary>
    public Control CreateSection() => new NotesSettingsView { DataContext = _viewModel ??= CreateViewModel() };

    private NotesSettingsPageViewModel CreateViewModel()
    {
        var viewModel = new NotesSettingsPageViewModel(settingsSource.Current);
        viewModel.PropertyChanged += (_, _) =>
        {
            settingsSource.Update(viewModel.ToSettings(settingsSource.Current));
            Changed?.Invoke(this, EventArgs.Empty);
        };
        return viewModel;
    }
}

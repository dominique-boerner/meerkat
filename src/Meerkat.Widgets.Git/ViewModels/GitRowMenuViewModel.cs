using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Meerkat.Widgets.Git.ViewModels;

/// <summary>A row of one of the lists: what a click on it opens, and the menu it has.</summary>
public interface IGitRow
{
    /// <summary>The page of the row in the browser.</summary>
    string WebUrl { get; }

    GitRowMenuViewModel Menu { get; }
}

/// <summary>One entry of the menu of a row.</summary>
public sealed class GitRowMenuItem(string title, Func<Task> run, bool isEnabled = true)
{
    public string Title { get; } = title;

    /// <summary>False while what the entry does is still running.</summary>
    public bool IsEnabled { get; } = isEnabled;

    public Func<Task> Run { get; } = run;

    /// <summary>Chooses the entry in the menu it is listed in; set by that menu.</summary>
    public ICommand? Choose { get; set; }
}

/// <summary>Entries of the menu that belong together: those of the widget, or those of one plugin.</summary>
/// <param name="Title">The plugin the entries come from; null for those of the widget.</param>
/// <param name="HasLine">A line sets the group apart from the one before it.</param>
public sealed record GitRowMenuGroup(string? Title, IReadOnlyList<GitRowMenuItem> Items, bool HasLine = true)
{
    public bool HasTitle => Title is not null;
}

/// <summary>
/// The menu of a row: what the widget offers for it, and below that what plugins offer on its report.
/// Choosing an entry closes the menu; what a plugin answers is shown with the row, where there is room for it.
/// </summary>
public sealed partial class GitRowMenuViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>Which row the menu belongs to, as the row itself names it.</summary>
    [ObservableProperty]
    private string _heading = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<GitRowMenuGroup> _groups = [];

    public void Open(string heading, IReadOnlyList<GitRowMenuGroup> groups)
    {
        foreach (var item in groups.SelectMany(group => group.Items))
        {
            item.Choose = ChooseCommand;
        }

        Heading = heading;
        Groups = groups;
        IsOpen = true;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ChooseAsync(GitRowMenuItem item)
    {
        IsOpen = false;
        return item.Run();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;
}

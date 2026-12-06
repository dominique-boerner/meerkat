using CommunityToolkit.Mvvm.Input;

namespace Meerkat.Widgets.Git.ViewModels;

/// <summary>The menu of a row: opening it in the browser, copying its link, and what plugins offer on it.</summary>
public sealed partial class GitWidgetViewModel
{
    /// <summary>
    /// Puts a text on the clipboard. The clipboard belongs to the window, so the view that shows the
    /// widget provides this; without it nothing can be copied.
    /// </summary>
    public Func<string, Task>? CopyText { get; set; }

    /// <summary>What the menu of a row lists: what the widget offers, then one group for each plugin.</summary>
    public IReadOnlyList<GitRowMenuGroup> MenuFor(IGitRow row)
    {
        var own = new List<GitRowMenuItem>
        {
            new("Open in browser", () =>
            {
                OpenUrl(row.WebUrl);
                return Task.CompletedTask;
            }),
        };
        if (row is PipelineRowViewModel { IsFailed: true } failed)
        {
            own.Add(new GitRowMenuItem("Open job log", () =>
            {
                OpenUrl(failed.JobLogUrl);
                return Task.CompletedTask;
            }));
        }

        own.Add(new GitRowMenuItem("Copy link", () => CopyAsync(row.WebUrl)));

        var groups = new List<GitRowMenuGroup> { new(null, own, HasLine: false) };
        var reportActions = row switch
        {
            PipelineRowViewModel pipeline => pipeline.ReportActions.Actions,
            ScheduleRowViewModel schedule => schedule.ReportActions.Actions,
            _ => [],
        };
        groups.AddRange(reportActions
            .GroupBy(action => action.Owner)
            .Select(group => new GitRowMenuGroup(
                group.Key,
                [.. group.Select(action => new GitRowMenuItem(action.Label, () => action.RunCommand.ExecuteAsync(null), action.IsIdle))])));
        return groups;
    }

    [RelayCommand]
    private void OpenMenu(IGitRow row) => row.Menu.Open(HeadingOf(row), MenuFor(row));

    private static string HeadingOf(IGitRow row) => row switch
    {
        PipelineRowViewModel pipeline => $"{pipeline.ProjectName} · {pipeline.RefText}",
        ScheduleRowViewModel schedule => $"{schedule.ProjectName} · {schedule.Name}",
        ChangeRequestRowViewModel changeRequest => $"{changeRequest.ProjectName} · {changeRequest.Reference}",
        _ => string.Empty,
    };

    private async Task CopyAsync(string text)
    {
        if (CopyText is not { } copy)
        {
            ActionError = "The link could not be copied: the clipboard is not available.";
            return;
        }

        try
        {
            await copy(text);
            ActionError = null;
        }
        catch (Exception exception)
        {
            ActionError = $"The link could not be copied: {exception.Message}";
        }
    }
}

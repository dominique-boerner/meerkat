namespace Meerkat.Platform.Remote;

/// <summary>What a running Meerkat can be asked to do from the command line, for example "meerkat toggle".</summary>
public enum RemoteCommand
{
    /// <summary>Opens the panel, or closes it.</summary>
    TogglePanel,

    /// <summary>Opens the search for actions.</summary>
    Search,

    /// <summary>Shows what Meerkat has on the screen, or hides it.</summary>
    ToggleVisibility,

    /// <summary>Opens the small window of the Notes widget for a quick note.</summary>
    CaptureNote,

    /// <summary>Opens the small window of the Notes widget for a new task.</summary>
    CaptureTask,

    /// <summary>Ends Meerkat.</summary>
    Quit,

    /// <summary>Asks what Meerkat shows right now. The answer is text, for a person or a test to read.</summary>
    Status,
}

/// <param name="Name">What is typed after "meerkat".</param>
/// <param name="Title">What the command does, as shown to the user.</param>
/// <param name="WidgetHotkey">For a command that does what a hotkey of a widget does: "widget/hotkey".</param>
public sealed record RemoteCommandInfo(RemoteCommand Command, string Name, string Title, string? WidgetHotkey = null);

public static class RemoteCommands
{
    public static IReadOnlyList<RemoteCommandInfo> All { get; } =
    [
        new(RemoteCommand.TogglePanel, "toggle", "Open or close the panel"),
        new(RemoteCommand.Search, "search", "Search actions"),
        new(RemoteCommand.ToggleVisibility, "visibility", "Show or hide Meerkat"),
        new(RemoteCommand.CaptureNote, "capture-note", "Quick note", "notes/quick-note"),
        new(RemoteCommand.CaptureTask, "capture-task", "New task", "notes/new-task"),
        new(RemoteCommand.Status, "status", "Tell what Meerkat shows"),
        new(RemoteCommand.Quit, "quit", "Quit Meerkat"),
    ];

    public static string Usage =>
        "Usage: meerkat [command]\n" + string.Concat(All.Select(info => $"  {info.Name,-14}{info.Title}\n"));

    public static RemoteCommandInfo Get(RemoteCommand command) => All.First(info => info.Command == command);

    public static bool TryParse(string? text, out RemoteCommand command)
    {
        var info = All.FirstOrDefault(candidate => candidate.Name == text);
        command = info?.Command ?? default;
        return info is not null;
    }
}

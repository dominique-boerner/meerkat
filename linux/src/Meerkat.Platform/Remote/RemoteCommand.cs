namespace Meerkat.Platform.Remote;

/// <summary>What a running Meerkat can be asked to do from the command line, e.g. "meerkat toggle".</summary>
public enum RemoteCommand
{
    /// <summary>Opens the panel, or closes it.</summary>
    TogglePanel,

    /// <summary>Opens the search for actions.</summary>
    Search,

    /// <summary>Hides Meerkat, or shows it again.</summary>
    ToggleVisibility,
    CaptureNote,
    CaptureTask,
    Quit,
}

/// <param name="Name">What is typed after "meerkat".</param>
/// <param name="Title">What the command does, as shown to the user.</param>
/// <param name="HotkeyId">
/// The id of the global hotkey that does the same, for those a widget brings along: "widget/hotkey", as the
/// settings keep them. Null for the commands of the shell.
/// </param>
public sealed record RemoteCommandInfo(RemoteCommand Command, string Name, string Title, string? HotkeyId = null);

public static class RemoteCommands
{
    public static IReadOnlyList<RemoteCommandInfo> All { get; } =
    [
        new(RemoteCommand.TogglePanel, "toggle", "Open or close the panel"),
        new(RemoteCommand.Search, "search", "Search actions"),
        new(RemoteCommand.ToggleVisibility, "visibility", "Show or hide Meerkat"),
        new(RemoteCommand.CaptureNote, "capture-note", "Quick note", "notes/quick-note"),
        new(RemoteCommand.CaptureTask, "capture-task", "New task", "notes/new-task"),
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

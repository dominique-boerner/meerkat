namespace Meerkat.Platform.Remote;

/// <summary>What a running Meerkat can be asked to do from the command line, for example "meerkat toggle".</summary>
public enum RemoteCommand
{
    /// <summary>Opens the panel, or closes it.</summary>
    TogglePanel,

    /// <summary>Opens the search for actions.</summary>
    Search,

    /// <summary>Ends Meerkat.</summary>
    Quit,

    /// <summary>Asks what Meerkat shows right now. The answer is text, for a person or a test to read.</summary>
    Status,
}

/// <param name="Name">What is typed after "meerkat".</param>
/// <param name="Title">What the command does, as shown to the user.</param>
public sealed record RemoteCommandInfo(RemoteCommand Command, string Name, string Title);

public static class RemoteCommands
{
    public static IReadOnlyList<RemoteCommandInfo> All { get; } =
    [
        new(RemoteCommand.TogglePanel, "toggle", "Open or close the panel"),
        new(RemoteCommand.Search, "search", "Search actions"),
        new(RemoteCommand.Status, "status", "Tell what Meerkat shows"),
        new(RemoteCommand.Quit, "quit", "Quit Meerkat"),
    ];

    public static string Usage =>
        "Usage: meerkat [command]\n" + string.Concat(All.Select(info => $"  {info.Name,-8}{info.Title}\n"));

    public static RemoteCommandInfo Get(RemoteCommand command) => All.First(info => info.Command == command);

    public static bool TryParse(string? text, out RemoteCommand command)
    {
        var info = All.FirstOrDefault(candidate => candidate.Name == text);
        command = info?.Command ?? default;
        return info is not null;
    }
}

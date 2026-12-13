namespace Meerkat.Platform.Remote;

/// <summary>What a start of Meerkat is to do.</summary>
/// <param name="Instance">Set if this process is the one that runs; whoever started it disposes it once Meerkat has ended.</param>
/// <param name="Command">A command to carry out once Meerkat is up, as in "meerkat toggle" while it was not running.</param>
/// <param name="ExitCode">What to return when <paramref name="Instance"/> is null and the process ends right away.</param>
public sealed record LaunchDecision(SingleInstance? Instance, RemoteCommand? Command, int ExitCode);

public static class AppLaunch
{
    // How often a start without a command tries for a place that is held by nobody who answers, and how
    // long it waits for an answer each time. A Meerkat that is still starting holds its place and answers
    // late; after the last attempt it is taken to be there.
    private const int PlaceAttempts = 3;

    private static readonly TimeSpan HolderPatience = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Decides at the start of the program, before any window, whether to run or only to pass the command
    /// line on to the Meerkat that runs already.
    /// </summary>
    /// <param name="output">Takes what is to be read by whoever started Meerkat, such as the answer to "status".</param>
    /// <exception cref="IOException">The socket cannot be created, so Meerkat cannot hold its place.</exception>
    public static LaunchDecision Start(IReadOnlyList<string> args, string socketPath, TextWriter output)
    {
        RemoteCommand? command = null;
        if (args.Count > 0)
        {
            if (args[0] is "--help" or "-h" or "help")
            {
                output.Write(RemoteCommands.Usage);
                return new LaunchDecision(null, null, 0);
            }

            if (!RemoteCommands.TryParse(args[0], out var parsed))
            {
                output.Write($"Unknown command '{args[0]}'.\n{RemoteCommands.Usage}");
                return new LaunchDecision(null, null, 2);
            }

            command = parsed;
        }

        // Starting in order to quit, or to tell that nothing is shown yet, would be of no use to anybody. So
        // these two look whether the place is taken and never take it. Taking it builds a socket, which
        // takes some ten milliseconds: asked again and again while Meerkat starts, as the check of the
        // start does, they held the place at each look that Meerkat has, and it ended as a second start.
        var onlyAsks = command is RemoteCommand.Quit or RemoteCommand.Status;
        if (onlyAsks && !SingleInstance.IsTaken(socketPath))
        {
            output.Write("Meerkat is not running.\n");
            return new LaunchDecision(null, null, command == RemoteCommand.Status ? 1 : 0);
        }

        for (var attempt = 1; ; attempt++)
        {
            if (!onlyAsks && SingleInstance.TryAcquire(socketPath) is { } instance)
            {
                return new LaunchDecision(instance, command, 0);
            }

            if (command is { } requested)
            {
                if (SingleInstance.TrySendAsync(socketPath, requested).GetAwaiter().GetResult() is not { } answer)
                {
                    output.Write("The running Meerkat did not answer.\n");
                    return new LaunchDecision(null, null, 1);
                }

                output.Write(answer);
                return new LaunchDecision(null, null, 0);
            }

            // A second start without a command does nothing. But the place may be held by one who only
            // asks whether Meerkat runs, which holds its lock for the moment of the look: a start at that
            // very moment must not give up for it. So the holder is asked, and only a Meerkat answers.
            if (attempt == PlaceAttempts
                || SingleInstance.TrySendAsync(socketPath, RemoteCommand.Status, HolderPatience).GetAwaiter().GetResult() is not null)
            {
                return new LaunchDecision(null, null, 0);
            }
        }
    }
}

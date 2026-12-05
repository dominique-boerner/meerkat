namespace Meerkat.Platform.Remote;

/// <summary>What a start of Meerkat is to do.</summary>
/// <param name="Instance">Set if this process is the one that runs; whoever started it disposes it once Meerkat has ended.</param>
/// <param name="Command">A command to carry out once Meerkat is up, as in "meerkat toggle" while it was not running.</param>
/// <param name="ExitCode">What to return when <paramref name="Instance"/> is null and the process ends right away.</param>
public sealed record LaunchDecision(SingleInstance? Instance, RemoteCommand? Command, int ExitCode);

public static class AppLaunch
{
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

        var instance = SingleInstance.TryAcquire(socketPath);
        if (instance is not null)
        {
            if (command is not (RemoteCommand.Quit or RemoteCommand.Status))
            {
                return new LaunchDecision(instance, command, 0);
            }

            // Starting in order to quit, or to tell that nothing is shown yet, would be of no use to anybody.
            instance.Dispose();
            output.Write("Meerkat is not running.\n");
            return new LaunchDecision(null, null, command == RemoteCommand.Status ? 1 : 0);
        }

        // A second start without a command does nothing.
        if (command is not { } requested)
        {
            return new LaunchDecision(null, null, 0);
        }

        if (SingleInstance.TrySendAsync(socketPath, requested).GetAwaiter().GetResult() is not { } answer)
        {
            output.Write("The running Meerkat did not answer.\n");
            return new LaunchDecision(null, null, 1);
        }

        output.Write(answer);
        return new LaunchDecision(null, null, 0);
    }
}

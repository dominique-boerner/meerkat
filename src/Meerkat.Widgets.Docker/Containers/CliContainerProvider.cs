using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Meerkat.Widgets.Docker.Processes;

namespace Meerkat.Widgets.Docker.Containers;

/// <summary>Reads and controls the containers of this computer with the docker CLI, however it is reached.</summary>
public abstract partial class CliContainerProvider(IProcessRunner processRunner) : IContainerProvider
{
    public const string LogTailLines = "200";

    /// <summary>The program that is started to run the docker CLI.</summary>
    protected abstract string Executable { get; }

    /// <summary>What it means when <see cref="Executable"/> cannot be started at all.</summary>
    protected abstract ContainerFailureKind StartFailureKind { get; }

    public async Task<IReadOnlyList<ContainerInfo>> ListAsync(CancellationToken cancellationToken) =>
        DockerOutputParser.ParseContainerList(
            await RunDockerAsync(["ps", "-a", "--format", "json"], cancellationToken).ConfigureAwait(false));

    public async Task<IReadOnlyList<ContainerStats>> GetStatsAsync(CancellationToken cancellationToken) =>
        DockerOutputParser.ParseStats(
            await RunDockerAsync(["stats", "--no-stream", "--format", "json"], cancellationToken).ConfigureAwait(false));

    public async Task<ContainerExit> GetExitAsync(string containerId, TimeSpan window, CancellationToken cancellationToken) =>
        DockerOutputParser.ParseExit(
            await RunDockerAsync(
                [.. DockerOutputParser.ExitEventArguments(Validated(containerId), window), "--format", "{{json .}}"],
                cancellationToken).ConfigureAwait(false));

    public async IAsyncEnumerable<LogLine> StreamLogsAsync(
        string containerId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var arguments = BuildArguments(["logs", "-f", "--timestamps", "--tail", LogTailLines, Validated(containerId)]);
        await foreach (var line in processRunner.StreamAsync(Executable, arguments, cancellationToken)
                           .ConfigureAwait(false))
        {
            var text = AnsiEscapeSequence().Replace(line.Text, string.Empty);
            yield return DockerOutputParser.ParseLogLine(text, line.IsError, DateTimeOffset.Now);
        }
    }

    public Task StartAsync(string containerId, CancellationToken cancellationToken) =>
        RunDockerAsync(["start", Validated(containerId)], cancellationToken);

    public Task StopAsync(string containerId, CancellationToken cancellationToken) =>
        RunDockerAsync(["stop", Validated(containerId)], cancellationToken);

    public Task RestartAsync(string containerId, CancellationToken cancellationToken) =>
        RunDockerAsync(["restart", Validated(containerId)], cancellationToken);

    /// <summary>The arguments of <see cref="Executable"/> that run docker with the given ones.</summary>
    protected abstract IReadOnlyList<string> BuildArguments(string[] dockerArguments);

    /// <summary>The command line as shown to the user.</summary>
    protected abstract string DescribeCommand(string[] dockerArguments);

    /// <summary>Why docker failed, read from what it printed.</summary>
    protected abstract ContainerFailureKind Classify(string details);

    protected static bool Contains(string text, string value) => text.Contains(value, StringComparison.OrdinalIgnoreCase);

    private async Task<string> RunDockerAsync(string[] dockerArguments, CancellationToken cancellationToken)
    {
        // The format only tells the program how to answer; it is of no interest to whoever reads the command.
        var commandText = DescribeCommand([.. dockerArguments.TakeWhile(argument => argument != "--format")]);

        ProcessResult result;
        try
        {
            result = await processRunner
                .RunAsync(Executable, BuildArguments(dockerArguments), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Win32Exception exception)
        {
            throw new ContainerProviderException(StartFailureKind, commandText, null, exception.Message);
        }

        if (result.ExitCode != 0)
        {
            var details = FirstNonEmpty(result.StandardError, result.StandardOutput)
                ?? $"exit code {result.ExitCode}";
            throw new ContainerProviderException(Classify(details), commandText, result.ExitCode, details);
        }

        return result.StandardOutput;
    }

    private static string Validated(string containerId) =>
        ContainerReference().IsMatch(containerId)
            ? containerId
            : throw new ArgumentException($"Invalid container reference '{containerId}'.", nameof(containerId));

    private static string? FirstNonEmpty(params string[] candidates) =>
        candidates.Select(candidate => candidate.Trim()).FirstOrDefault(candidate => candidate.Length > 0);

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9_.-]*$")]
    private static partial Regex ContainerReference();

    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]")]
    private static partial Regex AnsiEscapeSequence();
}

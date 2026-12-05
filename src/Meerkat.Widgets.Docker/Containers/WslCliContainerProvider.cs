using Meerkat.Widgets.Docker.Processes;

namespace Meerkat.Widgets.Docker.Containers;

/// <summary>The Docker in a WSL distribution of this computer, which is where Windows users mostly have it.</summary>
public sealed class WslCliContainerProvider(IProcessRunner processRunner, Func<string?> distributionAccessor)
    : CliContainerProvider(processRunner)
{
    private const string WslExecutable = "wsl.exe";

    protected override string Executable => WslExecutable;

    protected override ContainerFailureKind StartFailureKind => ContainerFailureKind.WslUnavailable;

    protected override ContainerFailureKind Classify(string details)
    {
        if (Contains(details, "Cannot connect to the Docker daemon") || Contains(details, "docker daemon running"))
        {
            return ContainerFailureKind.DaemonUnavailable;
        }

        // wsl.exe reports its own failures with codes like "Wsl/Service/WSL_E_DISTRO_NOT_FOUND".
        if (Contains(details, "WSL_E_") || Contains(details, "Wsl/"))
        {
            return ContainerFailureKind.WslUnavailable;
        }

        if (Contains(details, "execvpe") || Contains(details, "No such file or directory"))
        {
            return ContainerFailureKind.DockerNotInstalled;
        }

        return ContainerFailureKind.Other;
    }

    protected override string DescribeCommand(string[] dockerArguments)
    {
        var distribution = distributionAccessor();
        var prefix = string.IsNullOrWhiteSpace(distribution) ? "wsl" : $"wsl -d {distribution.Trim()}";
        return $"{prefix} docker {string.Join(' ', dockerArguments)}";
    }

    protected override IReadOnlyList<string> BuildArguments(string[] dockerArguments)
    {
        var arguments = new List<string>();
        var distribution = distributionAccessor();
        if (!string.IsNullOrWhiteSpace(distribution))
        {
            arguments.Add("-d");
            arguments.Add(distribution.Trim());
        }

        // --exec bypasses the Linux shell, so arguments are never subject to shell expansion.
        arguments.Add("--exec");
        arguments.Add("docker");
        arguments.AddRange(dockerArguments);
        return arguments;
    }
}

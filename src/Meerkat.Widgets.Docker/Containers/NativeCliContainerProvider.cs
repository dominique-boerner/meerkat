using Meerkat.Widgets.Docker.Processes;

namespace Meerkat.Widgets.Docker.Containers;

/// <summary>The Docker of this computer itself, as on Linux.</summary>
public sealed class NativeCliContainerProvider(IProcessRunner processRunner) : CliContainerProvider(processRunner)
{
    private const string DockerExecutable = "docker";

    protected override string Executable => DockerExecutable;

    protected override ContainerFailureKind StartFailureKind => ContainerFailureKind.LocalDockerNotInstalled;

    // The arguments reach docker as they are; no shell reads them on the way.
    protected override IReadOnlyList<string> BuildArguments(string[] dockerArguments) => dockerArguments;

    protected override string DescribeCommand(string[] dockerArguments) => $"docker {string.Join(' ', dockerArguments)}";

    protected override ContainerFailureKind Classify(string details)
    {
        // Asked first: the message about missing permission also mentions that the daemon cannot be connected to.
        if (Contains(details, "permission denied") && Contains(details, "docker"))
        {
            return ContainerFailureKind.LocalPermissionDenied;
        }

        // Docker words this differently from version to version.
        if (Contains(details, "Cannot connect to the Docker daemon")
            || Contains(details, "docker daemon running")
            || Contains(details, "failed to connect to the docker API"))
        {
            return ContainerFailureKind.LocalDaemonUnavailable;
        }

        return ContainerFailureKind.Other;
    }
}

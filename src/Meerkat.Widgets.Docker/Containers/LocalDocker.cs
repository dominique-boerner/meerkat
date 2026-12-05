namespace Meerkat.Widgets.Docker.Containers;

/// <summary>
/// How the Docker of this computer is reached: on Windows through the docker CLI of a WSL distribution,
/// everywhere else through the docker CLI of the computer itself, where there is no distribution to choose.
/// </summary>
public static class LocalDocker
{
    public static bool UsesWsl => OperatingSystem.IsWindows();
}

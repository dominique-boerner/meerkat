namespace Meerkat.Platform.Linux;

/// <summary>How the desktop knows Meerkat.</summary>
public static class LinuxApplication
{
    /// <summary>
    /// Names the desktop entry and is what the portal keeps the user's choices about the global hotkeys under,
    /// so it must not change between versions.
    /// </summary>
    public const string Id = "io.github.dominique_boerner.meerkat";

    /// <summary>
    /// What starts this copy of Meerkat again. An AppImage runs from a temporary mount, so there the image
    /// itself is meant and not the program inside it.
    /// </summary>
    public static string ExecutablePath => Resolve(
        Environment.ProcessPath ?? throw new InvalidOperationException("The path of the running program is unknown."),
        Environment.GetEnvironmentVariable("APPIMAGE"),
        Environment.GetEnvironmentVariable("APPDIR"));

    // The variables are inherited by everything an AppImage starts, so they only count for a program inside it.
    internal static string Resolve(string processPath, string? appImage, string? appDirectory) =>
        appImage is { Length: > 0 } && appDirectory is { Length: > 0 }
        && processPath.StartsWith(appDirectory.TrimEnd('/') + "/", StringComparison.Ordinal)
            ? appImage
            : processPath;
}

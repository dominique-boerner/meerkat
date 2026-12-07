namespace Meerkat.Platform.MacOS;

/// <summary>How macOS knows Meerkat.</summary>
public static class MacApplication
{
    /// <summary>
    /// The bundle identifier of Meerkat.app, which also names its entry among the login items. It must not
    /// change between versions.
    /// </summary>
    public const string Id = "io.github.dominique-boerner.meerkat";

    /// <summary>The program that runs, inside the bundle when Meerkat was started as an app.</summary>
    public static string ExecutablePath =>
        Environment.ProcessPath ?? throw new InvalidOperationException("The path of the running program is unknown.");

    /// <summary>The bundle the program runs from, such as /Applications/Meerkat.app; null outside one.</summary>
    public static string? BundlePath => FindBundle(ExecutablePath);

    // A program in a bundle lies in Contents/MacOS of it.
    internal static string? FindBundle(string executablePath)
    {
        var macOS = Path.GetDirectoryName(executablePath);
        var contents = macOS is null ? null : Path.GetDirectoryName(macOS);
        var bundle = contents is null ? null : Path.GetDirectoryName(contents);
        return bundle is not null
            && Path.GetFileName(macOS) == "MacOS"
            && Path.GetFileName(contents) == "Contents"
            && bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                ? bundle
                : null;
    }
}

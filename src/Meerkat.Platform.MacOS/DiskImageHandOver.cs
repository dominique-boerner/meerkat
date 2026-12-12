using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Meerkat.Platform.MacOS;

/// <summary>
/// Hands over the disk image of a release. Meerkat does not replace its app itself on macOS; a copy
/// that runs from an app is told that there is a new one, and gets its disk image.
/// </summary>
/// <param name="bundlePath">The app the program runs from; null outside one, as for a build started with <c>dotnet run</c>.</param>
/// <param name="home">The home folder of the user.</param>
/// <param name="architecture">The processor this copy is built for.</param>
/// <param name="open">Opens a file as the Finder would; defaults to <c>open</c>.</param>
public sealed class DiskImageHandOver(string? bundlePath, string home, Architecture architecture, Action<string>? open = null) : IUpdateHandOver
{
    public bool IsSupported => bundlePath is not null;

    public string Instruction => "Quit Meerkat and drag the new one into Applications, over the one that is there.";

    public string DownloadsDirectory { get; } = Path.Combine(home, "Downloads");

    public static DiskImageHandOver ForCurrentProcess() => new(
        MacApplication.BundlePath,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        RuntimeInformation.ProcessArchitecture);

    /// <summary>The disk image for the processor of this copy; a release has one flavour of it, which brings its runtime.</summary>
    public string AssetName(SemanticVersion version, bool selfContained) =>
        $"Meerkat-{version}-osx-{(architecture == Architecture.Arm64 ? "arm64" : "x64")}.dmg";

    /// <summary>Opens the disk image, which shows the app in it and the folder to drag it to.</summary>
    public void Show(string path) => (open ?? Open)(path);

    private static void Open(string path)
    {
        var startInfo = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
        startInfo.ArgumentList.Add(path);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The disk image could not be opened.");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"The disk image {path} could not be opened.");
        }
    }
}

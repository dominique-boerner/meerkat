namespace Meerkat.Platform.MacOS;

// What macOS has no answer to, or none that Meerkat asks for yet. Each says so in the way its interface
// has for a system that cannot do it, so the shell needs no word about macOS.

/// <summary>
/// For a system where Meerkat does not replace itself. On macOS an app of a release does, see
/// <see cref="AppBundleInstaller"/>; this stands in where a test needs an installer that cannot.
/// </summary>
internal sealed class NoUpdateInstaller : IUpdateInstaller
{
    public bool IsSupported => false;

    public void Install(string stagedExecutablePath) =>
        throw new NotSupportedException("Meerkat does not update itself on macOS.");

    public void RemoveLeftovers()
    {
    }
}

/// <summary>macOS keeps no list of installed programs: an app is installed by being where it is.</summary>
internal sealed class NoInstallationRecord : IInstallationRecord
{
    public bool Refresh(SemanticVersion runningVersion) => false;
}

/// <summary>
/// The sharing type of a window would ask macOS to leave it out of what is captured. Since macOS 15 screen
/// sharing and recordings through ScreenCaptureKit show such windows anyway, and notes can hold private
/// things, so the setting is not offered until it is known to work.
/// </summary>
internal sealed class NoScreenCaptureExclusion : IScreenCaptureExclusion
{
    public bool IsSupported => false;

    public void SetEnabled(bool enabled)
    {
    }
}

/// <summary>A monitor goes by the name the toolkit has for it, which is the one System Settings shows.</summary>
internal sealed class NoMonitorNames : IMonitorNames
{
    public string? NameAt(PixelRectangle bounds) => null;
}

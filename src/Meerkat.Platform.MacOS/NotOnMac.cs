namespace Meerkat.Platform.MacOS;

// What macOS has no answer to, or none that Meerkat asks for yet. Each says so in the way its interface
// has for a system that cannot do it, so the shell needs no word about macOS.

/// <summary>
/// There are no releases of Meerkat for macOS to update from: a copy is built from the source, and updated
/// by building it again.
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
/// Notifications of macOS are not asked for yet. Without them the status bar cannot be switched off,
/// and stays, as it does on Linux where there is no session bus.
/// </summary>
internal sealed class NoDesktopNotifications : IDesktopNotifications
{
    public bool IsSupported => false;

    public Task ShowAsync(string title, string message, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Meerkat does not show notifications on macOS yet.");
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

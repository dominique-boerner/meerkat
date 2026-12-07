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

/// <summary>A monitor goes by the name the toolkit has for it, which is the one System Settings shows.</summary>
internal sealed class NoMonitorNames : IMonitorNames
{
    public string? NameAt(PixelRectangle bounds) => null;
}

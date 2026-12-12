namespace Meerkat.Platform.Linux;

// What Linux has no answer to, or none that Meerkat asks for yet. Each says so in the way its interface
// has for a system that cannot do it, so the shell needs no word about Linux.

/// <summary>
/// Meerkat does not replace itself on Linux: how it got there differs, as a package, an AppImage or a
/// folder, and each has its own way to be updated. A copy from an archive of a release is handed the
/// archive of the new one, see <see cref="ArchiveHandOver"/>.
/// </summary>
internal sealed class NoUpdateInstaller : IUpdateInstaller
{
    public bool IsSupported => false;

    public void Install(string stagedExecutablePath) =>
        throw new NotSupportedException("Meerkat does not update itself on Linux.");

    public void RemoveLeftovers()
    {
    }
}

/// <summary>There is no list of installed programs that Meerkat itself would have to keep right.</summary>
internal sealed class NoInstallationRecord : IInstallationRecord
{
    public bool Refresh(SemanticVersion runningVersion) => false;
}

/// <summary>Neither X11 nor Wayland lets a window ask to be left out of what is captured.</summary>
internal sealed class NoScreenCaptureExclusion : IScreenCaptureExclusion
{
    public bool IsSupported => false;

    public void SetEnabled(bool enabled)
    {
    }
}

/// <summary>No other name is asked for yet; a monitor goes by what the toolkit calls it.</summary>
internal sealed class NoMonitorNames : IMonitorNames
{
    public string? NameAt(PixelRectangle bounds) => null;
}

/// <summary>Wayland keeps the place of the pointer from programs, so it is not asked for.</summary>
internal sealed class NoPointerPosition : IPointerPosition
{
    public PixelPosition? Current => null;
}

/// <summary>Every desktop has its own setting for animations; none is read yet.</summary>
internal sealed class SystemAnimationsAlwaysOn : ISystemAnimations
{
    public bool AreEnabled => true;
}

/// <summary>
/// The windows are left as the toolkit makes them: the status bar shows in the list of windows and takes
/// the pointer over its whole area. What X11 can do about that is not asked yet.
/// </summary>
internal sealed class PlainOverlayWindows : IOverlayWindows
{
    public void Configure(nint window, OverlayWindowKind kind, bool above = true)
    {
    }

    public void SetClickableArea(nint window, IReadOnlyList<PixelRectangle>? rectangles)
    {
    }
}

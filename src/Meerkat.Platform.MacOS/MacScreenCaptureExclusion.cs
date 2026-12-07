using Meerkat.Platform.MacOS.Native;

namespace Meerkat.Platform.MacOS;

/// <summary>
/// Keeps the windows of Meerkat out of screenshots, recordings and shared screens by their sharing type.
/// Windows are caught as they appear, whoever opens them, so that menus and the windows of plugins are
/// covered as well.
/// </summary>
internal sealed class MacScreenCaptureExclusion : IScreenCaptureExclusion, IDisposable
{
    private const long SharingNone = 0;
    private const long SharingReadOnly = 1;

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    private MainLoopTimer? _timer;
    private bool _isEnabled;

    public bool IsSupported => true;

    public void SetEnabled(bool enabled)
    {
        if (enabled == _isEnabled)
        {
            return;
        }

        _isEnabled = enabled;

        // Kept once it was needed, also while switched off: it puts back what it changed.
        _timer ??= new MainLoopTimer(Interval, Apply);
        Apply();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void Apply()
    {
        var wanted = _isEnabled ? SharingNone : SharingReadOnly;
        var windows = ObjC.Get(ObjC.Get(ObjC.Class("NSApplication"), "sharedApplication"), "windows");
        var count = ObjC.GetLong(windows, "count");
        for (long index = 0; index < count; index++)
        {
            var window = ObjC.objc_msgSend_nint(windows, ObjC.Selector("objectAtIndex:"), (nint)index);
            if (ObjC.GetLong(window, "sharingType") != wanted)
            {
                ObjC.Set(window, "setSharingType:", wanted);
            }
        }
    }
}

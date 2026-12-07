using System.Runtime.InteropServices;
using Meerkat.Platform.MacOS.Native;

namespace Meerkat.Platform.MacOS;

/// <summary>
/// The overlay windows on macOS, asked of AppKit directly. AppKit has no shape for where a window takes the
/// pointer, and it does not let clicks through where a window is transparent either. So a window lets
/// clicks through while the pointer is over a part of it that is not clickable, which a timer of the main
/// loop checks. The same timer gives the keyboard back to the app the user worked in once Meerkat shows
/// nothing that takes it, as Windows does by itself when such a window disappears.
/// </summary>
internal sealed class MacOverlayWindows : IOverlayWindows, IPointerPosition, IDisposable
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    // NSWindowCollectionBehavior: on every space and above apps in full screen, untouched by Mission
    // Control and left out of the cycling through windows with Cmd+`.
    private const long CanJoinAllSpaces = 1 << 0;
    private const long Stationary = 1 << 4;
    private const long IgnoresCycle = 1 << 6;
    private const long FullScreenAuxiliary = 1 << 8;

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(25);

    // How many checks in a row Meerkat has to show nothing to work in before it gives the keyboard back, so
    // that a window that replaces another does not lose it in between.
    private const int IdleChecksBeforeYielding = 6;

    // By the number AppKit gives a window once it is shown: a window that was closed is then simply not
    // found again, where its address could already belong to something else.
    private readonly Dictionary<long, IReadOnlyList<PixelRectangle>> _clickable = [];
    private readonly Dictionary<long, bool> _ignoring = [];

    // Areas of windows that were not shown yet and so have no number, by their address until they are.
    private readonly Dictionary<nint, IReadOnlyList<PixelRectangle>> _pending = [];

    private MainLoopTimer? _timer;
    private int _idleChecks;

    /// <summary>
    /// The pointer in the coordinates of the toolkit: points from the top left corner of the primary
    /// screen, which is what it calls pixels on macOS as well.
    /// </summary>
    public PixelPosition? Current
    {
        get
        {
            var location = PointerLocation();
            return location is { } point ? new PixelPosition((int)Math.Round(point.X), (int)Math.Round(point.Y)) : null;
        }
    }

    public void Configure(nint window, OverlayWindowKind kind)
    {
        var nsWindow = WindowOf(window);
        if (nsWindow == 0)
        {
            return;
        }

        EnsureTimer();
        ObjC.Set(nsWindow, "setCollectionBehavior:", CanJoinAllSpaces | Stationary | IgnoresCycle | FullScreenAuxiliary);

        // The bar stays when Meerkat gives the keyboard back by hiding, and a click on it does not make
        // Meerkat the active app: the editor keeps the keyboard. NSPanel does the same for its own kind.
        var isBar = kind == OverlayWindowKind.StatusBar;
        ObjC.Set(nsWindow, "setCanHide:", !isBar);
        if (ObjC.RespondsTo(nsWindow, "_setPreventsActivation:"))
        {
            ObjC.Set(nsWindow, "_setPreventsActivation:", isBar);
        }

        if (!isBar)
        {
            // A panel is about to take the keyboard; it cannot while Meerkat is hidden.
            var application = Application;
            if (ObjC.GetBool(application, "isHidden"))
            {
                ObjC.objc_msgSend(application, ObjC.Selector("unhideWithoutActivation"));
            }
        }

        if (_pending.Remove(window, out var rectangles) || _pending.Remove(nsWindow, out rectangles))
        {
            Remember(nsWindow, rectangles);
        }
    }

    public void SetClickableArea(nint window, IReadOnlyList<PixelRectangle>? rectangles)
    {
        var nsWindow = WindowOf(window);
        if (nsWindow == 0)
        {
            return;
        }

        EnsureTimer();
        if (rectangles is null)
        {
            _pending.Remove(window);
            var number = ObjC.GetLong(nsWindow, "windowNumber");
            _clickable.Remove(number);
            _ignoring.Remove(number);
            ObjC.Set(nsWindow, "setIgnoresMouseEvents:", false);
            return;
        }

        if (ObjC.GetLong(nsWindow, "windowNumber") <= 0)
        {
            _pending[window] = rectangles;
            return;
        }

        Remember(nsWindow, rectangles);
        Check();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private static nint Application => ObjC.Get(ObjC.Class("NSApplication"), "sharedApplication");

    /// <summary>The window behind a handle of the toolkit, which names either the window or its view.</summary>
    private static nint WindowOf(nint handle)
    {
        if (handle == 0)
        {
            return 0;
        }

        if (ObjC.RespondsTo(handle, "setIgnoresMouseEvents:"))
        {
            return handle;
        }

        return ObjC.RespondsTo(handle, "window") ? ObjC.Get(handle, "window") : 0;
    }

    /// <summary>Where the pointer is, in points from the top left corner of the primary screen.</summary>
    private static CGPoint? PointerLocation()
    {
        var mouseEvent = CGEventCreate(0);
        if (mouseEvent == 0)
        {
            return null;
        }

        try
        {
            return CGEventGetLocation(mouseEvent);
        }
        finally
        {
            CoreFoundation.Release(mouseEvent);
        }
    }

    private void Remember(nint nsWindow, IReadOnlyList<PixelRectangle> rectangles)
    {
        var number = ObjC.GetLong(nsWindow, "windowNumber");
        if (number > 0)
        {
            _clickable[number] = rectangles;
        }
    }

    private void EnsureTimer() => _timer ??= new MainLoopTimer(Interval, Check);

    private void Check()
    {
        LetClicksThrough();
        YieldWhenIdle();
    }

    private void LetClicksThrough()
    {
        if (_clickable.Count == 0)
        {
            return;
        }

        var application = Application;
        var pointer = PointerLocation();

        // While a button is held something is being dragged or pressed: the window keeps the pointer until
        // it is let go, wherever it moves.
        var isPressed = ObjC.GetLong(ObjC.Class("NSEvent"), "pressedMouseButtons") != 0;
        var primaryHeight = PrimaryScreenHeight();
        foreach (var (number, rectangles) in _clickable.ToList())
        {
            var window = ObjC.objc_msgSend_nint(application, ObjC.Selector("windowWithWindowNumber:"), (nint)number);
            if (window == 0)
            {
                // Closed: its number will not come back.
                _clickable.Remove(number);
                _ignoring.Remove(number);
                continue;
            }

            if (pointer is not { } location || !ObjC.GetBool(window, "isVisible"))
            {
                continue;
            }

            var frame = ObjC.GetRect(window, "frame");
            var scale = ObjC.GetDouble(window, "backingScaleFactor") is > 0 and var factor ? factor : 1;

            // The pointer counts from the top of the primary screen, the frame from its bottom.
            var x = (location.X - frame.X) * scale;
            var y = (frame.Y + frame.Height - (primaryHeight - location.Y)) * scale;
            // Away from the window it takes clicks again, so that the pointer that comes back finds it ready
            // where it is clickable. A click that comes before the next check is then lost on the window,
            // which is better than one on the bar that reaches the app below.
            var isOverWindow = x >= 0 && y >= 0 && x < frame.Width * scale && y < frame.Height * scale;
            var isClickable = rectangles.Any(rectangle =>
                x >= rectangle.X && x < rectangle.X + rectangle.Width && y >= rectangle.Y && y < rectangle.Y + rectangle.Height);
            var ignore = isOverWindow && !isClickable;
            var wasIgnoring = _ignoring.TryGetValue(number, out var previous) && previous;
            if (ignore != wasIgnoring && !(ignore && isPressed))
            {
                _ignoring[number] = ignore;
                ObjC.Set(window, "setIgnoresMouseEvents:", ignore);
            }
        }
    }

    // Meerkat as the active app without a window to work in would keep the keyboard from everyone. Hiding
    // it makes macOS hand the keyboard to the app before, as it does for Spotlight; the bar cannot be hidden.
    private void YieldWhenIdle()
    {
        var application = Application;
        if (!ObjC.GetBool(application, "isActive") || ObjC.GetBool(application, "isHidden") || ShowsAWindowToWorkIn(application))
        {
            _idleChecks = 0;
            return;
        }

        if (++_idleChecks >= IdleChecksBeforeYielding)
        {
            _idleChecks = 0;
            ObjC.objc_msgSend_void_nint(application, ObjC.Selector("hide:"), 0);
        }
    }

    private static bool ShowsAWindowToWorkIn(nint application)
    {
        var windows = ObjC.Get(application, "windows");
        var count = ObjC.GetLong(windows, "count");
        for (long index = 0; index < count; index++)
        {
            var window = ObjC.objc_msgSend_nint(windows, ObjC.Selector("objectAtIndex:"), (nint)index);
            if (ObjC.GetBool(window, "isVisible") && ObjC.GetBool(window, "canHide"))
            {
                return true;
            }
        }

        return false;
    }

    private static double PrimaryScreenHeight()
    {
        var screens = ObjC.Get(ObjC.Class("NSScreen"), "screens");
        if (ObjC.GetLong(screens, "count") == 0)
        {
            return 0;
        }

        var primary = ObjC.objc_msgSend_nint(screens, ObjC.Selector("objectAtIndex:"), 0);
        return ObjC.GetRect(primary, "frame").Height;
    }

    [DllImport(CoreGraphics)]
    private static extern nint CGEventCreate(nint source);

    [DllImport(CoreGraphics)]
    private static extern CGPoint CGEventGetLocation(nint mouseEvent);
}

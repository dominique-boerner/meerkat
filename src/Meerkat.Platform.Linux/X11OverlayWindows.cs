using System.Runtime.InteropServices;

namespace Meerkat.Platform.Linux;

/// <summary>
/// Asks the X server what the toolkit has no way to ask, over a connection of its own. On a Wayland
/// desktop that is XWayland, and the window manager the one of the desktop, KWin on KDE. Only used on
/// the UI thread.
/// </summary>
internal sealed class X11OverlayWindows : IOverlayWindows, IPointerPosition, IDisposable
{
    private const string Xlib = "libX11.so.6";
    private const string Xfixes = "libXfixes.so.3";

    private const int PropertyModeReplace = 0;
    private const int ClientMessage = 33;
    private const long SubstructureNotifyMask = 1 << 19;
    private const long SubstructureRedirectMask = 1 << 20;
    private const long InputHint = 1;
    private const int ShapeInput = 2;
    private const int Unmapped = 0;
    private const nint SourceIsPager = 2;
    private const nint AtomType = 4;
    private const nint CardinalType = 6;
    private static readonly nint AllDesktops = unchecked((nint)0xFFFFFFFFu);

    private static readonly string[] States =
    [
        "_NET_WM_STATE_ABOVE",
        "_NET_WM_STATE_SKIP_TASKBAR",
        "_NET_WM_STATE_SKIP_PAGER",
        "_NET_WM_STATE_STICKY",

        // KDE's own: keeps the window out of Alt+Tab, as a tool window is on Windows.
        "_KDE_NET_WM_STATE_SKIP_SWITCHER",
    ];

    private readonly nint _display;
    private readonly nint _root;
    private readonly bool _hasXFixes;
    private readonly bool _tellsThePointer;
    private readonly Lock _gate = new();
    private bool _isClosed;

    private X11OverlayWindows(nint display, bool hasXFixes, bool tellsThePointer)
    {
        _display = display;
        _root = XDefaultRootWindow(display);
        _hasXFixes = hasXFixes;
        _tellsThePointer = tellsThePointer;
    }

    // Under Wayland the X server only knows the pointer while it is over one of its own windows, and
    // goes on telling the place it saw last. A place that may be old is worse than none.
    public PixelPosition? Current
    {
        get
        {
            lock (_gate)
            {
                return !_isClosed && _tellsThePointer
                    && XQueryPointer(_display, _root, out _, out _, out var x, out var y, out _, out _, out _) != 0
                        ? new PixelPosition(x, y)
                        : null;
            }
        }
    }

    public void Configure(nint window, OverlayWindowKind kind)
    {
        lock (_gate)
        {
            if (!_isClosed)
            {
                ConfigureOpen(window, kind);
            }
        }
    }

    public void SetClickableArea(nint window, IReadOnlyList<PixelRectangle>? rectangles)
    {
        lock (_gate)
        {
            if (!_isClosed)
            {
                SetClickableAreaOpen(window, rectangles);
            }
        }
    }

    // Asked for twice where one object answers two interfaces, and a window may still ask afterwards:
    // Xlib takes neither, it ends the process.
    public void Dispose()
    {
        lock (_gate)
        {
            if (!_isClosed)
            {
                _isClosed = true;
                XCloseDisplay(_display);
            }
        }
    }

    /// <summary>Connects to the X server of this session.</summary>
    /// <param name="log">Told what is missing, and what Meerkat does without it.</param>
    /// <returns>Null if there is no X server to talk to, or the library to do so is missing.</returns>
    public static X11OverlayWindows? TryOpen(Action<string>? log = null)
    {
        try
        {
            var display = XOpenDisplay(0);
            if (display == 0)
            {
                return null;
            }

            var hasXFixes = false;
            try
            {
                // The version has to be asked before the extension takes any request.
                var major = 5;
                var minor = 0;
                hasXFixes = XFixesQueryExtension(display, out _, out _) != 0 && XFixesQueryVersion(display, ref major, ref minor) != 0;
            }
            catch (DllNotFoundException)
            {
                log?.Invoke("libXfixes is missing, so the status bar takes clicks beyond what it shows.");
            }

            var isWayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };
            return new X11OverlayWindows(display, hasXFixes, tellsThePointer: !isWayland);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            log?.Invoke($"The X server cannot be asked: {exception.Message}");
            return null;
        }
    }

    private void ConfigureOpen(nint window, OverlayWindowKind kind)
    {
        if (window == 0)
        {
            return;
        }

        if (kind == OverlayWindowKind.StatusBar)
        {
            RefuseKeyboard(window);
        }

        var states = States.Select(name => XInternAtom(_display, name, onlyIfExists: 0)).ToArray();
        if (IsShown(window))
        {
            // A window that is shown is changed by asking the window manager.
            var state = XInternAtom(_display, "_NET_WM_STATE", 0);
            foreach (var atom in states)
            {
                SendToWindowManager(window, state, 1, atom, 0, SourceIsPager);
            }

            SendToWindowManager(window, XInternAtom(_display, "_NET_WM_DESKTOP", 0), AllDesktops, SourceIsPager, 0, 0);
        }
        else
        {
            // One that is not yet is read by the window manager when it appears.
            XChangeProperty(_display, window, XInternAtom(_display, "_NET_WM_STATE", 0), AtomType, 32, PropertyModeReplace, states, states.Length);
            XChangeProperty(_display, window, XInternAtom(_display, "_NET_WM_DESKTOP", 0), CardinalType, 32, PropertyModeReplace, [AllDesktops], 1);
        }

        XFlush(_display);
    }

    private void SetClickableAreaOpen(nint window, IReadOnlyList<PixelRectangle>? rectangles)
    {
        if (!_hasXFixes || window == 0)
        {
            return;
        }

        nint region = 0;
        if (rectangles is not null)
        {
            var native = rectangles
                .Select(rectangle => new XRectangle
                {
                    X = (short)Math.Clamp(rectangle.X, short.MinValue, short.MaxValue),
                    Y = (short)Math.Clamp(rectangle.Y, short.MinValue, short.MaxValue),
                    Width = (ushort)Math.Clamp(rectangle.Width, 0, ushort.MaxValue),
                    Height = (ushort)Math.Clamp(rectangle.Height, 0, ushort.MaxValue),
                })
                .ToArray();
            region = XFixesCreateRegion(_display, native, native.Length);
        }

        // Without a region the window takes the pointer wherever it is.
        XFixesSetWindowShapeRegion(_display, window, ShapeInput, 0, 0, region);
        if (region != 0)
        {
            XFixesDestroyRegion(_display, region);
        }

        XFlush(_display);
    }

    private bool IsShown(nint window) =>
        XGetWindowAttributes(_display, window, out var attributes) != 0 && attributes.MapState != Unmapped;

    // Without the input hint the window manager never gives the window the keyboard, not even on a click,
    // so the application the user works in keeps it.
    private void RefuseKeyboard(nint window)
    {
        var existing = XGetWMHints(_display, window);
        var hints = existing != 0 ? Marshal.PtrToStructure<XWmHints>(existing) : default;
        hints.Flags |= (nint)InputHint;
        hints.Input = 0;
        XSetWMHints(_display, window, ref hints);
        if (existing != 0)
        {
            XFree(existing);
        }
    }

    private void SendToWindowManager(nint window, nint messageType, nint data0, nint data1, nint data2, nint data3)
    {
        var message = new XClientMessageEvent
        {
            Type = ClientMessage,
            Window = window,
            MessageType = messageType,
            Format = 32,
            Data0 = data0,
            Data1 = data1,
            Data2 = data2,
            Data3 = data3,
        };
        XSendEvent(_display, _root, propagate: 0, (nint)(SubstructureNotifyMask | SubstructureRedirectMask), ref message);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XRectangle
    {
        public short X;
        public short Y;
        public ushort Width;
        public ushort Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWmHints
    {
        public nint Flags;
        public int Input;
        public int InitialState;
        public nint IconPixmap;
        public nint IconWindow;
        public int IconX;
        public int IconY;
        public nint IconMask;
        public nint WindowGroup;
    }

    // As large as the union of all events, which Xlib reads as a whole.
    [StructLayout(LayoutKind.Sequential, Size = 192)]
    private struct XClientMessageEvent
    {
        public int Type;
        public nint Serial;
        public int SendEvent;
        public nint Display;
        public nint Window;
        public nint MessageType;
        public int Format;
        public nint Data0;
        public nint Data1;
        public nint Data2;
        public nint Data3;
        public nint Data4;
    }

    // What the server knows about a window. Only whether it is shown is read; the rest keeps the fields in place.
    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int BorderWidth;
        public int Depth;
        public nint Visual;
        public nint Root;
        public int Class;
        public int BitGravity;
        public int WinGravity;
        public int BackingStore;
        public nint BackingPlanes;
        public nint BackingPixel;
        public int SaveUnder;
        public nint Colormap;
        public int MapInstalled;
        public int MapState;
        public nint AllEventMasks;
        public nint YourEventMask;
        public nint DoNotPropagateMask;
        public int OverrideRedirect;
        public nint Screen;
    }

    [DllImport(Xlib)]
    private static extern int XGetWindowAttributes(nint display, nint window, out XWindowAttributes attributes);

    [DllImport(Xlib)]
    private static extern nint XOpenDisplay(nint name);

    [DllImport(Xlib)]
    private static extern int XCloseDisplay(nint display);

    [DllImport(Xlib)]
    private static extern nint XDefaultRootWindow(nint display);

    [DllImport(Xlib)]
    private static extern int XFlush(nint display);

    [DllImport(Xlib)]
    private static extern int XFree(nint data);

    [DllImport(Xlib)]
    private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int onlyIfExists);

    [DllImport(Xlib)]
    private static extern int XChangeProperty(nint display, nint window, nint property, nint type, int format, int mode, nint[] data, int elements);

    [DllImport(Xlib)]
    private static extern int XSendEvent(nint display, nint window, int propagate, nint eventMask, ref XClientMessageEvent message);

    [DllImport(Xlib)]
    private static extern int XQueryPointer(nint display, nint window, out nint root, out nint child, out int rootX, out int rootY, out int x, out int y, out uint mask);

    [DllImport(Xlib)]
    private static extern nint XGetWMHints(nint display, nint window);

    [DllImport(Xlib)]
    private static extern int XSetWMHints(nint display, nint window, ref XWmHints hints);

    [DllImport(Xfixes)]
    private static extern int XFixesQueryExtension(nint display, out int eventBase, out int errorBase);

    [DllImport(Xfixes)]
    private static extern int XFixesQueryVersion(nint display, ref int major, ref int minor);

    [DllImport(Xfixes)]
    private static extern nint XFixesCreateRegion(nint display, XRectangle[] rectangles, int count);

    [DllImport(Xfixes)]
    private static extern void XFixesDestroyRegion(nint display, nint region);

    [DllImport(Xfixes)]
    private static extern void XFixesSetWindowShapeRegion(nint display, nint window, int kind, int x, int y, nint region);
}

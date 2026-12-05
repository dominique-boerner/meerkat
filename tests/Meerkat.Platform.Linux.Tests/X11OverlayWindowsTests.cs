using System.Runtime.InteropServices;

namespace Meerkat.Platform.Linux.Tests;

/// <summary>
/// Against a real X server and a window of its own that is never shown. Where there is no X server the
/// tests have nothing to say; CI sets MEERKAT_NEEDS_X11, so that they cannot pass there by saying nothing.
/// </summary>
public sealed class X11OverlayWindowsTests : IDisposable
{
    private const string Xlib = "libX11.so.6";
    private const string Xext = "libXext.so.6";
    private const int ShapeInput = 2;
    private const long InputHint = 1;

    private readonly X11OverlayWindows? _windows;
    private readonly nint _display;
    private readonly nint _window;

    public X11OverlayWindowsTests()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        _windows = X11OverlayWindows.TryOpen();
        if (_windows is null)
        {
            Assert.Null(Environment.GetEnvironmentVariable("MEERKAT_NEEDS_X11"));
            return;
        }

        _display = XOpenDisplay(0);
        _window = XCreateSimpleWindow(_display, XDefaultRootWindow(_display), 0, 0, 800, 600, 0, 0, 0);
        XSync(_display, 0);
    }

    public void Dispose()
    {
        _windows?.Dispose();
        if (_display != 0)
        {
            XDestroyWindow(_display, _window);
            XCloseDisplay(_display);
        }
    }

    [Fact]
    public void StatusBar_StaysOnTopInNoListOfWindowsOnEveryDesktop_AndRefusesTheKeyboard()
    {
        if (_windows is null)
        {
            return;
        }

        _windows.Configure(_window, OverlayWindowKind.StatusBar);
        XSync(_display, 0);

        var states = Property("_NET_WM_STATE");
        Assert.Contains(Atom("_NET_WM_STATE_ABOVE"), states);
        Assert.Contains(Atom("_NET_WM_STATE_SKIP_TASKBAR"), states);
        Assert.Contains(Atom("_NET_WM_STATE_SKIP_PAGER"), states);
        Assert.Contains(Atom("_NET_WM_STATE_STICKY"), states);
        Assert.Equal(0xFFFFFFFF, Assert.Single(Property("_NET_WM_DESKTOP")) & 0xFFFFFFFF);

        var (flags, input) = Hints();
        Assert.Equal(InputHint, flags & InputHint);
        Assert.Equal(0, input);
    }

    [Fact]
    public void Panel_IsInNoListOfWindowsEither_ButIsNotToldToRefuseTheKeyboard()
    {
        if (_windows is null)
        {
            return;
        }

        _windows.Configure(_window, OverlayWindowKind.Panel);
        XSync(_display, 0);

        Assert.Contains(Atom("_NET_WM_STATE_SKIP_TASKBAR"), Property("_NET_WM_STATE"));
        Assert.Equal(0, Hints().Flags & InputHint);
    }

    [Fact]
    public void ClickableArea_IsWhatTheRectanglesCover_AndNullGivesTheWholeWindowBack()
    {
        if (_windows is null)
        {
            return;
        }

        _windows.SetClickableArea(_window, [new PixelRectangle(500, 10, 280, 40), new PixelRectangle(400, 56, 380, 90)]);
        XSync(_display, 0);
        Assert.Equal([(500, 10, 280, 40), (400, 56, 380, 90)], InputShape());

        _windows.SetClickableArea(_window, []);
        XSync(_display, 0);
        Assert.Empty(InputShape());

        _windows.SetClickableArea(_window, null);
        XSync(_display, 0);
        Assert.Equal([(0, 0, 800, 600)], InputShape());
    }

    [Fact]
    public void Pointer_HasAPlace_UnlessWaylandKeepsItFromTheXServer()
    {
        if (_windows is null)
        {
            return;
        }

        if (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 })
        {
            Assert.Null(_windows.Current);
        }
        else
        {
            Assert.NotNull(_windows.Current);
        }
    }

    [Fact]
    public void OnceClosed_ItIsClosedOnlyOnce_AndAnswersWithNothing()
    {
        if (_windows is null)
        {
            return;
        }

        // The container closes it once for every interface it answers.
        _windows.Dispose();
        _windows.Dispose();

        _windows.Configure(_window, OverlayWindowKind.StatusBar);
        _windows.SetClickableArea(_window, null);
        Assert.Null(_windows.Current);
        XSync(_display, 0);
        Assert.Empty(Property("_NET_WM_STATE"));
    }

    [Fact]
    public void AWindowThatDoesNotExist_IsLeftAlone()
    {
        if (_windows is null)
        {
            return;
        }

        _windows.Configure(0, OverlayWindowKind.StatusBar);
        _windows.SetClickableArea(0, null);
    }

    private nint Atom(string name) => XInternAtom(_display, name, 0);

    // The values of a property of 32 bits, which Xlib hands out as one native integer each.
    private List<long> Property(string name)
    {
        XGetWindowProperty(_display, _window, Atom(name), 0, 64, 0, 0, out _, out _, out var count, out _, out var data);
        var values = new List<long>();
        for (var index = 0; index < (int)count; index++)
        {
            values.Add(Marshal.ReadIntPtr(data, index * nint.Size));
        }

        if (data != 0)
        {
            XFree(data);
        }

        return values;
    }

    private (long Flags, int Input) Hints()
    {
        var hints = XGetWMHints(_display, _window);
        if (hints == 0)
        {
            return (0, 0);
        }

        var result = ((long)Marshal.ReadIntPtr(hints), Marshal.ReadInt32(hints, nint.Size));
        XFree(hints);
        return result;
    }

    private List<(int X, int Y, int Width, int Height)> InputShape()
    {
        var data = XShapeGetRectangles(_display, _window, ShapeInput, out var count, out _);
        var rectangles = new List<(int, int, int, int)>();
        for (var index = 0; index < count; index++)
        {
            var offset = index * 8;
            rectangles.Add((
                Marshal.ReadInt16(data, offset),
                Marshal.ReadInt16(data, offset + 2),
                (ushort)Marshal.ReadInt16(data, offset + 4),
                (ushort)Marshal.ReadInt16(data, offset + 6)));
        }

        if (data != 0)
        {
            XFree(data);
        }

        return rectangles;
    }

    [DllImport(Xlib)]
    private static extern nint XOpenDisplay(nint name);

    [DllImport(Xlib)]
    private static extern int XCloseDisplay(nint display);

    [DllImport(Xlib)]
    private static extern nint XDefaultRootWindow(nint display);

    [DllImport(Xlib)]
    private static extern nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint borderWidth, nuint border, nuint background);

    [DllImport(Xlib)]
    private static extern int XDestroyWindow(nint display, nint window);

    [DllImport(Xlib)]
    private static extern int XSync(nint display, int discard);

    [DllImport(Xlib)]
    private static extern int XFree(nint data);

    [DllImport(Xlib)]
    private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int onlyIfExists);

    [DllImport(Xlib)]
    private static extern int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length, int delete, nint requestedType, out nint actualType, out int actualFormat, out nuint count, out nuint bytesAfter, out nint data);

    [DllImport(Xlib)]
    private static extern nint XGetWMHints(nint display, nint window);

    [DllImport(Xext)]
    private static extern nint XShapeGetRectangles(nint display, nint window, int kind, out int count, out int ordering);
}

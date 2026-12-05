using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows.Tests;

/// <summary>Against a real window of Windows that is never shown.</summary>
public sealed class WindowsOverlayWindowsTests : IDisposable
{
    private const int ExtendedStyle = -20;
    private const long ToolWindow = 0x00000080;
    private const long NoActivate = 0x08000000;
    private const long Topmost = 0x00000008;
    private const uint Popup = 0x80000000;

    private readonly WindowsOverlayWindows _windows = new();
    private readonly IntPtr _window = CreateWindowEx((uint)Topmost, "STATIC", string.Empty, Popup, 0, 0, 800, 600, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

    public void Dispose() => DestroyWindow(_window);

    [Fact]
    public void StatusBar_NeverTakesTheKeyboard_AndIsInNoListOfWindows()
    {
        _windows.Configure(_window, OverlayWindowKind.StatusBar);

        Assert.Equal(ToolWindow | NoActivate | Topmost, Style() & (ToolWindow | NoActivate | Topmost));
    }

    [Fact]
    public void Panel_TakesTheKeyboard_AlsoAfterItWasConfiguredAsSomethingElse()
    {
        _windows.Configure(_window, OverlayWindowKind.StatusBar);

        _windows.Configure(_window, OverlayWindowKind.Panel);

        Assert.Equal(ToolWindow | Topmost, Style() & (ToolWindow | NoActivate | Topmost));
    }

    [Fact]
    public void ClickableArea_IsWhatTheRectanglesCover()
    {
        _windows.SetClickableArea(_window, [new PixelRectangle(500, 10, 280, 40), new PixelRectangle(400, 56, 380, 90)]);

        Assert.True(IsInRegion(520, 20));
        Assert.True(IsInRegion(410, 100));
        // Beside the bar, though within the box around both rectangles.
        Assert.False(IsInRegion(410, 20));
        Assert.False(IsInRegion(100, 300));
    }

    [Fact]
    public void ClickableArea_WithoutRectangles_TakesNothing()
    {
        _windows.SetClickableArea(_window, []);

        Assert.False(IsInRegion(1, 1));
    }

    [Fact]
    public void ClickableArea_Null_GivesTheWholeWindowBack()
    {
        _windows.SetClickableArea(_window, [new PixelRectangle(0, 0, 10, 10)]);

        _windows.SetClickableArea(_window, null);

        Assert.False(HasRegion());
    }

    private long Style() => GetWindowLongPtr(_window, ExtendedStyle).ToInt64();

    private bool HasRegion()
    {
        var copy = CreateRectRgn(0, 0, 0, 0);
        try
        {
            // 0 is the answer for a window without a region.
            return GetWindowRgn(_window, copy) != 0;
        }
        finally
        {
            DeleteObject(copy);
        }
    }

    private bool IsInRegion(int x, int y)
    {
        var copy = CreateRectRgn(0, 0, 0, 0);
        try
        {
            Assert.NotEqual(0, GetWindowRgn(_window, copy));
            return PtInRegion(copy, x, y);
        }
        finally
        {
            DeleteObject(copy);
        }
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint extendedStyle, string className, string windowName, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern int GetWindowRgn(IntPtr window, IntPtr region);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PtInRegion(IntPtr region, int x, int y);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);
}

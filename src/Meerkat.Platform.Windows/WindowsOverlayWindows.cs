using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows;

/// <summary>
/// The overlay windows on Windows. A window that is drawn by composition gets every click within its
/// bounds, also where it is transparent, so what is clickable is cut out as the region of the window.
/// </summary>
internal sealed class WindowsOverlayWindows : IOverlayWindows
{
    private const int ExtendedStyle = -20;
    private const long ToolWindow = 0x00000080;
    private const long NoActivate = 0x08000000;
    private const int CombineOr = 2;

    public void Configure(nint window, OverlayWindowKind kind)
    {
        // A tool window is left out of Alt+Tab and the taskbar. No-activate keeps the keyboard in the
        // application below even when the window is clicked.
        var style = GetWindowLongPtr(window, ExtendedStyle).ToInt64() | ToolWindow;
        style = kind == OverlayWindowKind.StatusBar ? style | NoActivate : style & ~NoActivate;
        SetWindowLongPtr(window, ExtendedStyle, new IntPtr(style));
    }

    public void SetClickableArea(nint window, IReadOnlyList<PixelRectangle>? rectangles)
    {
        if (rectangles is null)
        {
            _ = SetWindowRgn(window, IntPtr.Zero, redraw: true);
            return;
        }

        // An empty region, which the rectangles are added to; with none of them the window takes nothing.
        var region = CreateRectRgn(0, 0, 0, 0);
        foreach (var rectangle in rectangles)
        {
            var part = CreateRectRgn(rectangle.X, rectangle.Y, rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height);
            _ = CombineRgn(region, region, part, CombineOr);
            DeleteObject(part);
        }

        // The window owns the region from here on; only one that was refused is ours to delete.
        if (SetWindowRgn(window, region, redraw: true) == 0)
        {
            DeleteObject(region);
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr window, IntPtr region, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern int CombineRgn(IntPtr destination, IntPtr first, IntPtr second, int mode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);
}

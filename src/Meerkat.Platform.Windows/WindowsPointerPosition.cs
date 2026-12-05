using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows;

internal sealed class WindowsPointerPosition : IPointerPosition
{
    // Windows refuses while the desktop is not that of the user, for example while the screen is locked.
    public PixelPosition? Current => GetCursorPos(out var point) ? new PixelPosition(point.X, point.Y) : null;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }
}

using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows;

/// <summary>
/// The names Windows gives the outputs of its graphics cards, such as \\.\DISPLAY1. They are what
/// Meerkat has always stored for a monitor on Windows.
/// </summary>
internal sealed class WindowsMonitorNames : IMonitorNames
{
    // Without this, Windows answers with the nearest monitor for a rectangle that lies on none.
    private const uint NoneIfOutside = 0;

    public string? NameAt(PixelRectangle bounds)
    {
        var rectangle = new Rect
        {
            Left = bounds.X,
            Top = bounds.Y,
            Right = bounds.X + bounds.Width,
            Bottom = bounds.Y + bounds.Height,
        };
        var monitor = MonitorFromRect(ref rectangle, NoneIfOutside);
        if (monitor == IntPtr.Zero)
        {
            return null;
        }

        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(monitor, ref info) && info.Device.Length > 0 ? info.Device : null;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Rect rectangle, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }
}

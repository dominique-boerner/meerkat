using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows;

/// <summary>
/// A window nobody sees, to receive what Windows sends to a window. It belongs to the thread that made
/// it and gets its messages while that thread handles its own, as the thread of the user interface does.
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private static readonly IntPtr MessageOnly = new(-3);

    // One class per window, so that several can exist in one process, as in the tests.
    private readonly string _className = $"Meerkat.{Guid.NewGuid():N}";

    // Windows keeps only the address; without this field the delegate would be collected.
    private readonly WindowProcedure _procedure;
    private readonly Action<uint, IntPtr, IntPtr> _onMessage;

    public MessageWindow(Action<uint, IntPtr, IntPtr> onMessage)
    {
        _onMessage = onMessage;
        _procedure = HandleMessage;
        var windowClass = new WindowClass
        {
            Size = (uint)Marshal.SizeOf<WindowClass>(),
            Procedure = _procedure,
            Instance = GetModuleHandle(null),
            ClassName = _className,
        };
        if (RegisterClassEx(ref windowClass) == 0)
        {
            throw new Win32Exception();
        }

        Handle = CreateWindowEx(0, _className, string.Empty, 0, 0, 0, 0, 0, MessageOnly, IntPtr.Zero, windowClass.Instance, IntPtr.Zero);
        if (Handle == IntPtr.Zero)
        {
            var error = new Win32Exception();
            UnregisterClass(_className, windowClass.Instance);
            throw error;
        }
    }

    public IntPtr Handle { get; }

    public void Dispose()
    {
        DestroyWindow(Handle);
        UnregisterClass(_className, GetModuleHandle(null));
    }

    private IntPtr HandleMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        _onMessage(message, wParam, lParam);
        return DefWindowProc(window, message, wParam, lParam);
    }

    private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "RegisterClassExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WindowClass windowClass);

    [DllImport("user32.dll", EntryPoint = "UnregisterClassW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterClass(string className, IntPtr instance);

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(
        uint extendedStyle,
        string className,
        string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        IntPtr parent,
        IntPtr menu,
        IntPtr instance,
        IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Size;
        public uint Style;
        public WindowProcedure Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr SmallIcon;
    }
}

using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows.Tests;

public sealed class WindowsPointerPositionTests
{
    // Where the pointer is on this computer is not for a test to know, and a test does not move it;
    // that the answer is the one of Windows is.
    [Fact]
    public void Position_IsTheOneWindowsTells()
    {
        var position = new WindowsPointerPosition().Current;

        if (GetCursorPos(out var expected))
        {
            // The pointer may move between the two questions.
            Assert.NotNull(position);
            Assert.InRange(position.Value.X, expected.X - 200, expected.X + 200);
            Assert.InRange(position.Value.Y, expected.Y - 200, expected.Y + 200);
        }
        else
        {
            Assert.Null(position);
        }
    }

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

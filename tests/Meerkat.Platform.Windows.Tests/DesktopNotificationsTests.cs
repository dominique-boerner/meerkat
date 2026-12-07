using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows.Tests;

public sealed class DesktopNotificationsTests
{
    [Fact]
    public void WhatWindowsIsHanded_HasTheSizeWindowsExpects()
    {
        var data = WindowsDesktopNotifications.Describe("Meerkat", "api crashed");

        Assert.Equal(IntPtr.Size == 8 ? 976u : 956u, data.Size);
        Assert.Equal(("Meerkat", "api crashed"), (data.InfoTitle, data.Info));
    }

    [Fact]
    public void AMessageThatIsOnlyATitle_IsShownAsItsText()
    {
        var data = WindowsDesktopNotifications.Describe("api crashed", string.Empty);

        Assert.Equal((string.Empty, "api crashed"), (data.InfoTitle, data.Info));
    }

    [Fact]
    public void WhatIsTooLong_IsCutAndSaysSo()
    {
        Assert.Equal("abcd", WindowsDesktopNotifications.Fit("abcd", 4));
        Assert.Equal("abc…", WindowsDesktopNotifications.Fit("abcde", 4));

        // Not between the two halves of one character.
        Assert.Equal("ab…", WindowsDesktopNotifications.Fit("ab\U0001F600de", 4));

        var data = WindowsDesktopNotifications.Describe(new string('t', 200), new string('m', 500));
        Assert.Equal(WindowsDesktopNotifications.TitleLength, data.InfoTitle.Length);
        Assert.Equal(WindowsDesktopNotifications.MessageLength, data.Info.Length);
    }

    /// <summary>
    /// Against the notification area of the system. Where there is none, as for a service, the message
    /// cannot be shown and the call says so.
    /// </summary>
    [Fact]
    public async Task AMessage_IsHandedToTheNotificationArea_AndItsIconGoesWithIt()
    {
        using var notifications = new WindowsDesktopNotifications();
        Assert.True(notifications.IsSupported);
        if (FindWindow("Shell_TrayWnd", null) == IntPtr.Zero)
        {
            return;
        }

        await notifications.ShowAsync("Meerkat", "api crashed");
        await notifications.ShowAsync("Meerkat", "worker crashed");
        Assert.True(notifications.IsIconShown);

        SendMessage(
            notifications.WindowHandle,
            WindowsDesktopNotifications.CallbackMessage,
            IntPtr.Zero,
            WindowsDesktopNotifications.BalloonTimedOut);

        Assert.False(notifications.IsIconShown);
    }

    [Fact]
    public async Task ACancelledMessage_IsNotShown()
    {
        using var notifications = new WindowsDesktopNotifications();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => notifications.ShowAsync("Meerkat", "api crashed", new CancellationToken(canceled: true)));

        Assert.False(notifications.IsIconShown);
    }

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, nint lParam);
}

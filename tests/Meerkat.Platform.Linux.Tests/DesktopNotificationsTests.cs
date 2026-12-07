using System.ComponentModel;
using System.Diagnostics;
using Tmds.DBus.Protocol;

namespace Meerkat.Platform.Linux.Tests;

public sealed class DesktopNotificationsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task WithoutASessionBus_NothingCanBeShownAndItSaysSo(string? address)
    {
        var notifications = new DBusDesktopNotifications("meerkat", address);

        Assert.False(notifications.IsSupported);
        await Assert.ThrowsAsync<NotSupportedException>(() => notifications.ShowAsync("Meerkat", "Down"));
    }

    [Fact]
    public void WhatIsTold_IsNotReadAsMarkup() =>
        Assert.Equal("a &lt;b&gt; &amp;amp; c", DBusDesktopNotifications.Escape("a <b> &amp; c"));

    /// <summary>Against a bus of its own with a notification service that only takes note.</summary>
    [Fact]
    public async Task AMessage_ReachesTheNotificationServiceOfTheDesktop()
    {
        using var bus = PrivateBus.TryStart();
        if (bus is null)
        {
            return;
        }

        var service = new FakeNotificationService();
        using var server = new DBusConnection(bus.Address);
        await server.ConnectAsync();
        server.AddMethodHandler(service);
        await server.RequestNameAsync("org.freedesktop.Notifications");

        var notifications = new DBusDesktopNotifications("meerkat", bus.Address);
        Assert.True(notifications.IsSupported);
        await notifications.ShowAsync("Meerkat", "api <1> crashed", new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);

        Assert.Equal(("Meerkat", "meerkat", "Meerkat", "api &lt;1&gt; crashed"), Assert.Single(service.Shown));
    }

    private sealed class FakeNotificationService : IPathMethodHandler
    {
        public List<(string Application, string Icon, string Title, string Body)> Shown { get; } = [];

        public string Path => "/org/freedesktop/Notifications";

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var reader = context.Request.GetBodyReader();
            var application = reader.ReadString();
            reader.ReadUInt32();
            var icon = reader.ReadString();
            Shown.Add((application, icon, reader.ReadString(), reader.ReadString()));

            using var writer = context.CreateReplyWriter("u");
            writer.WriteUInt32(1);
            context.Reply(writer.CreateMessage());
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PrivateBus(Process daemon, string address) : IDisposable
    {
        public string Address => address;

        /// <summary>Null where there is no dbus-daemon to start, as on Windows.</summary>
        public static PrivateBus? TryStart()
        {
            if (!OperatingSystem.IsLinux())
            {
                return null;
            }

            try
            {
                var daemon = Process.Start(new ProcessStartInfo("dbus-daemon", ["--session", "--nofork", "--print-address=1"])
                {
                    RedirectStandardOutput = true,
                })!;
                return new PrivateBus(daemon, daemon.StandardOutput.ReadLine()!);
            }
            catch (Win32Exception)
            {
                return null;
            }
        }

        public void Dispose()
        {
            daemon.Kill();
            daemon.WaitForExit();
            daemon.Dispose();
        }
    }
}

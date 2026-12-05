using System.ComponentModel;
using Avalonia;
using Meerkat.Abstractions;
using Meerkat.App.Animation;
using Meerkat.App.Overlay;
using Meerkat.App.Security;
using Meerkat.App.Startup;
using Meerkat.App.Tray;
using Meerkat.Platform.Remote;
using Meerkat.Platform.Secrets;

namespace Meerkat.App.Linux.Tests;

public sealed class ShellHelperTests
{
    private static readonly ScreenInfo Laptop = new("eDP-1", new PixelRect(0, 0, 1920, 1200), new PixelRect(0, 0, 1920, 1150), 1.25, IsPrimary: false);
    private static readonly ScreenInfo Desk = new("DP-1", new PixelRect(1920, 0, 2560, 1440), new PixelRect(1920, 0, 2560, 1400), 1.25, IsPrimary: true);

    [Fact]
    public void AMonitorThatIsGone_IsReplacedByThePrimaryOne()
    {
        Assert.Equal(Laptop, MonitorLocator.Resolve([Laptop, Desk], "eDP-1"));
        Assert.Equal(Desk, MonitorLocator.Resolve([Laptop, Desk], "HDMI-9"));
        Assert.Equal(Desk, MonitorLocator.Resolve([Laptop, Desk], null));
        Assert.Equal(Laptop, MonitorLocator.Resolve([Laptop], null));
        Assert.True(MonitorLocator.Resolve([], null).Bounds.Width > 0);
    }

    [Fact]
    public void TheMonitorUnderThePointer_IsFound()
    {
        Assert.Equal(Laptop, MonitorLocator.At([Laptop, Desk], new PixelPoint(10, 10)));
        Assert.Equal(Desk, MonitorLocator.At([Laptop, Desk], new PixelPoint(2000, 10)));
        Assert.Equal(Desk, MonitorLocator.At([Laptop, Desk], null));
    }

    [Fact]
    public void Monitors_AreOfferedByTheNameOfTheirOutput()
    {
        var options = MonitorLocator.GetOptions([Laptop, Desk]);

        Assert.Equal(new string?[] { null, "DP-1", "eDP-1" }, options.Select(option => option.DeviceName));
        Assert.Equal("DP-1 – 2048 × 1152 (primary)", options[1].DisplayName);
    }

    [Theory]
    [InlineData("[KDE]\nAnimationDurationFactor=0\n", true)]
    [InlineData("[KDE]\nAnimationDurationFactor=0.5\n", false)]
    [InlineData("[General]\nName=x\n", false)]
    public void Animations_AreOffWhenTheDesktopSaysSo(string kdeglobals, bool isSwitchedOff)
    {
        using var folder = new TemporaryFolder();
        File.WriteAllText(folder.Combine("kdeglobals"), kdeglobals);

        Assert.Equal(isSwitchedOff, Motion.IsSwitchedOff(folder.Combine("kdeglobals")));
        Assert.False(Motion.IsSwitchedOff(folder.Combine("missing")));
    }

    [Fact]
    public void CommandsThatArriveEarly_AreRunOnceTheApplicationIsUp()
    {
        var queue = new RemoteCommandQueue();
        var run = new List<RemoteCommand>();
        queue.Receive(RemoteCommand.Search);
        queue.Receive(RemoteCommand.TogglePanel);

        queue.Attach(run.Add);
        queue.Receive(RemoteCommand.Quit);

        Assert.Equal([RemoteCommand.Search, RemoteCommand.TogglePanel, RemoteCommand.Quit], run);
    }

    [Fact]
    public void AKeyringThatRefuses_IsReportedTheWayTheSharedPagesCatchIt()
    {
        var store = new ReportingSecretStore(new LockedStore());

        Assert.Equal("locked", Assert.Throws<Win32Exception>(() => store.Write("a", "b")).Message);
        Assert.Throws<Win32Exception>(() => store.Delete("a"));
        Assert.Null(store.Read("a"));
    }

    [Fact]
    public void ThePages_HearOfChangesThroughTheWeakEventManager()
    {
        var source = new Source();
        var heard = 0;
        System.Windows.WeakEventManager<Source, EventArgs>.AddHandler(source, nameof(Source.Changed), (_, _) => heard++);

        source.Raise();

        Assert.Equal(1, heard);
    }

    [Fact]
    public void WhatAMessageSays_IsNotReadAsMarkup() =>
        Assert.Equal("a &amp; &lt;b&gt;", DesktopNotifier.Escape("a & <b>"));

    [Fact]
    public void TheApplication_HoldsNoUpdaterAndAsksNoReleaseServer()
    {
        var assembly = typeof(Meerkat.App.App).Assembly;

        // Only the stand-in the shared view models ask whether an update is pending.
        Assert.Equal(
            "UpdateViewModel",
            Assert.Single(assembly.GetTypes(), type => type.Namespace == "Meerkat.App.Updates").Name);
        Assert.False(new Meerkat.App.Updates.UpdateViewModel().HasUpdate);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => reference.Name == "System.Net.Http");

        var content = File.ReadAllBytes(assembly.Location);
        foreach (var text in new[] { "github.com", "releases" })
        {
            Assert.Equal(-1, content.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes(text)));
        }
    }

    private sealed class Source
    {
        public event EventHandler<EventArgs>? Changed;

        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class LockedStore : IWidgetSecretStore
    {
        public string? Read(string key) => null;

        public void Write(string key, string secret) => throw new SecretStoreException("locked");

        public void Delete(string key) => throw new SecretStoreException("locked");
    }
}

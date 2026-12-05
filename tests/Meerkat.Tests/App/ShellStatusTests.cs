using Avalonia;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

public sealed class ShellStatusTests
{
    // A check that starts Meerkat reads these lines, so they are spelled out here.
    [Fact]
    public void Status_HasALineForEachThingMeerkatShows()
    {
        var status = ShellStatus.Describe(
            isVisible: true,
            isPanelOpen: true,
            isSearchOpen: false,
            isSettingsOpen: false,
            new PixelRect(3200, 12, 620, 48),
            widgets: 5);

        Assert.Equal("visible: yes\npanel: open\nsearch: closed\nsettings: closed\nstatus-bar: 3200,12 620x48\nwidgets: 5\n", status);
    }

    [Fact]
    public void Status_SaysSoWhereThereIsNoStatusBarYet()
    {
        var status = ShellStatus.Describe(isVisible: false, isPanelOpen: false, isSearchOpen: true, isSettingsOpen: true, statusBar: null, widgets: 0);

        Assert.Equal("visible: no\npanel: closed\nsearch: open\nsettings: open\nstatus-bar: none\nwidgets: 0\n", status);
    }
}

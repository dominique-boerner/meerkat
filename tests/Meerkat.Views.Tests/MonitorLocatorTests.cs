using Avalonia;
using Avalonia.Controls;
using Meerkat.App.Overlay;
using Meerkat.Platform;

namespace Meerkat.Views.Tests;

public sealed class MonitorLocatorTests
{
    private static readonly PixelRect Left = new(0, 0, 3840, 2160);
    private static readonly PixelRect Right = new(3840, 0, 1920, 1080);

    [Fact]
    public Task Monitor_GoesByTheNameOfTheSystem_AndKeepsWhatItCallsItself() => Headless.Run(() =>
    {
        var window = Headless.Show(new TextBlock());
        var names = new Names("OUTPUT7");

        var monitor = Assert.Single(MonitorLocator.From(window.Screens, names));

        Assert.Equal("OUTPUT7", monitor.Name);
        Assert.Equal(window.Screens.All[0].DisplayName, monitor.Model);
        var bounds = window.Screens.All[0].Bounds;
        Assert.Equal(new PixelRectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height), Assert.Single(names.Asked));
        window.Close();
    });

    [Fact]
    public Task Monitor_GoesByWhatItCallsItself_WhereTheSystemHasNoName() => Headless.Run(() =>
    {
        var window = Headless.Show(new TextBlock());

        var monitor = Assert.Single(MonitorLocator.From(window.Screens, new Names(null)));

        Assert.Equal(window.Screens.All[0].DisplayName, monitor.Name);
        Assert.Null(monitor.Model);
        window.Close();
    });

    [Fact]
    public void MonitorOfTheSettings_IsFoundByItsName_AndThePrimaryOneWhenItIsGone()
    {
        ScreenInfo[] monitors =
        [
            new("OUTPUT1", Left, Left, 1.5, IsPrimary: true, "Same model"),
            new("OUTPUT2", Right, Right, 1, IsPrimary: false, "Same model"),
        ];

        Assert.Equal(Right, MonitorLocator.Resolve(monitors, "OUTPUT2").Bounds);
        Assert.Equal(Left, MonitorLocator.Resolve(monitors, "OUTPUT3").Bounds);
        Assert.Equal(Left, MonitorLocator.Resolve(monitors, "Same model").Bounds);
        Assert.Equal(Left, MonitorLocator.Resolve(monitors, null).Bounds);
    }

    [Fact]
    public void MonitorTheBarWasDraggedTo_IsTheOneItsWorkingAreaBelongsTo_UnlessItIsTheOneOfTheSettings()
    {
        var left = new ScreenInfo("DP-1", Left, new PixelRect(0, 0, 3840, 2100), 2, IsPrimary: true);
        var right = new ScreenInfo("HDMI-1", Right, new PixelRect(3840, 0, 1920, 1040), 1, IsPrimary: false);
        var unnamed = new ScreenInfo(null, new PixelRect(-1920, 0, 1920, 1080), new PixelRect(-1920, 0, 1920, 1040), 1, IsPrimary: false);
        IReadOnlyList<ScreenInfo> monitors = [left, right, unnamed];

        Assert.Same(right, MonitorLocator.DraggedTo(monitors, right.WorkingArea, null));
        Assert.Same(left, MonitorLocator.DraggedTo(monitors, left.WorkingArea, "HDMI-1"));

        // Where it was: by its name, and as the primary one, which no name means.
        Assert.Null(MonitorLocator.DraggedTo(monitors, right.WorkingArea, "HDMI-1"));
        Assert.Null(MonitorLocator.DraggedTo(monitors, left.WorkingArea, null));

        // Nothing to store: an area no monitor has, none at all, and a monitor that cannot be named.
        Assert.Null(MonitorLocator.DraggedTo(monitors, new PixelRect(0, 0, 10, 10), null));
        Assert.Null(MonitorLocator.DraggedTo(monitors, null, null));
        Assert.Null(MonitorLocator.DraggedTo(monitors, unnamed.WorkingArea, null));
    }

    [Fact]
    public void MonitorOfThePointer_IsTheOneThePointerIsOn_AndTheOneOfTheSettingsWhereThatIsNotKnown()
    {
        ScreenInfo[] monitors =
        [
            new("OUTPUT1", Left, Left, 1.5, IsPrimary: true),
            new("OUTPUT2", Right, Right, 1, IsPrimary: false),
        ];

        Assert.Equal(Right, MonitorLocator.At(monitors, new PixelPoint(4000, 500), "OUTPUT1").Bounds);
        Assert.Equal(Left, MonitorLocator.At(monitors, new PixelPoint(100, 2000), "OUTPUT2").Bounds);

        // The system does not tell, or the pointer is between two monitors.
        Assert.Equal(Right, MonitorLocator.At(monitors, null, "OUTPUT2").Bounds);
        Assert.Equal(Right, MonitorLocator.At(monitors, new PixelPoint(4000, 1500), "OUTPUT2").Bounds);
        Assert.Equal(Left, MonitorLocator.At(monitors, null, null).Bounds);
    }

    [Fact]
    public void Choice_TellsTwoMonitorsOfTheSameModelApart()
    {
        ScreenInfo[] monitors =
        [
            new("OUTPUT2", Right, Right, 1, IsPrimary: false, "Same model"),
            new("OUTPUT1", Left, Left, 1.5, IsPrimary: true, "Same model"),
        ];

        var options = MonitorLocator.GetOptions(monitors);

        Assert.Equal([null, "OUTPUT1", "OUTPUT2"], options.Select(option => option.DeviceName));
        Assert.Equal(
            ["Primary monitor", "1 · Same model – 2560 × 1440 (primary)", "2 · Same model – 1920 × 1080"],
            options.Select(option => option.DisplayName));
    }

    [Fact]
    public void Choice_ShowsTheNameAlone_WhereItIsAllThereIs()
    {
        var options = MonitorLocator.GetOptions([new ScreenInfo("Some model", Right, Right, 1, IsPrimary: true)]);

        Assert.Equal("Some model – 1920 × 1080 (primary)", options[1].DisplayName);
    }

    private sealed class Names(string? name) : IMonitorNames
    {
        public List<PixelRectangle> Asked { get; } = [];

        public string? NameAt(PixelRectangle bounds)
        {
            Asked.Add(bounds);
            return name;
        }
    }
}

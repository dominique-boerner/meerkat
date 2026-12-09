namespace Meerkat.Platform.MacOS.Tests;

/// <summary>How often the windows are checked for where the pointer is.</summary>
public sealed class MacOverlayWindowsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(MacOverlayWindows.NearDistance)]
    public void NearAWindow_ThePointerIsCheckedOften(double distance)
    {
        Assert.Equal(MacOverlayWindows.NearInterval, MacOverlayWindows.IntervalFor(isActive: false, distance));
    }

    [Fact]
    public void AwayFromEveryWindow_ThePointerIsCheckedRarely()
    {
        Assert.Equal(MacOverlayWindows.FarInterval, MacOverlayWindows.IntervalFor(isActive: false, MacOverlayWindows.NearDistance + 1));
        Assert.True(MacOverlayWindows.FarInterval > MacOverlayWindows.NearInterval);
    }

    [Fact]
    public void WhileNoWindowIsShown_ThePointerIsCheckedRarely()
    {
        Assert.Equal(MacOverlayWindows.FarInterval, MacOverlayWindows.IntervalFor(isActive: false, distance: null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(5000d)]
    public void WhileMeerkatIsTheActiveApp_ItIsCheckedOftenWhereverThePointerIs(double? distance)
    {
        // It has to give the keyboard back as soon as it shows nothing to work in.
        Assert.Equal(MacOverlayWindows.NearInterval, MacOverlayWindows.IntervalFor(isActive: true, distance));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(150, 20, 0)]
    [InlineData(300, 40, 0)]
    [InlineData(-30, 20, 30)]
    [InlineData(330, 20, 30)]
    [InlineData(150, -12, 12)]
    [InlineData(150, 52, 12)]
    [InlineData(-30, 100, 60)]
    public void TheDistanceToAWindow_IsHowFarThePointerIsOutsideOfIt(double x, double y, double expected)
    {
        Assert.Equal(expected, MacOverlayWindows.DistanceTo(x, y, width: 300, height: 40));
    }
}

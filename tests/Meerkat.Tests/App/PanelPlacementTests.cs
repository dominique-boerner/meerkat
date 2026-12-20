using Avalonia;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

public class PanelPlacementTests
{
    private const double MinimumHeight = 360;

    private static readonly Size Bar = new(300, 30);
    private static readonly Size FullHd = new(1920, 1040);
    private static readonly Size Wanted = new(680, 640);
    private static readonly EdgeGap Gap = EdgeGap.Standard;

    // The panel grows away from the bar towards the middle of the screen, and its head stays where the bar was.
    [Theory]
    [InlineData(1, 0, PanelGrowth.Left, false)]
    [InlineData(0, 0, PanelGrowth.Right, false)]
    [InlineData(1, 1, PanelGrowth.Left, true)]
    [InlineData(0, 1, PanelGrowth.Right, true)]
    [InlineData(0.5, 0, PanelGrowth.BothSides, false)]
    [InlineData(0.5, 1, PanelGrowth.BothSides, true)]
    public void Panel_GrowsAwayFromTheBar_TowardsTheMiddleOfTheScreen(double x, double y, PanelGrowth growth, bool growsUp)
    {
        var placement = Compute(x, y);

        Assert.Equal(growth, placement.Growth);
        Assert.Equal(growsUp, placement.GrowsUp);
        Assert.Equal(Wanted, placement.Panel.Size);

        // The edge the head is at is the edge of the bar.
        Assert.Equal(growsUp ? placement.Bar.Bottom : placement.Bar.Top, growsUp ? placement.Panel.Bottom : placement.Panel.Top, precision: 6);
        switch (growth)
        {
            case PanelGrowth.Left:
                Assert.Equal(placement.Bar.Right, placement.Panel.Right, precision: 6);
                break;
            case PanelGrowth.Right:
                Assert.Equal(placement.Bar.Left, placement.Panel.Left, precision: 6);
                break;
            default:
                Assert.Equal(placement.Bar.Center.X, placement.Panel.Center.X, precision: 6);
                break;
        }
    }

    // The panel is as wide as the user set it or as the page needs, whichever is more.
    [Theory]
    [InlineData(680.0, 1200.0, 1200.0)]
    [InlineData(1000.0, 600.0, 1000.0)]
    [InlineData(680.0, null, 680.0)]
    [InlineData(680.0, double.NaN, 680.0)]
    [InlineData(680.0, double.PositiveInfinity, 680.0)]
    public void WantedWidth_IsTheGeneralWidth_OrWhatThePageNeedsWhenThatIsMore(double general, double? needed, double expected)
    {
        Assert.Equal(expected, PanelPlacement.WantedWidth(general, needed));
    }

    // Dragging the corner on a page that needs more room must not make every other page that wide.
    [Theory]
    [InlineData(680.0, null, 900.0, 900.0)]
    [InlineData(680.0, 600.0, 900.0, 900.0)]
    [InlineData(680.0, 1100.0, 1050.0, 680.0)]
    [InlineData(680.0, 1100.0, 1100.0, 680.0)]
    [InlineData(680.0, 1100.0, 1300.0, 1300.0)]
    [InlineData(1200.0, 1100.0, 1000.0, 1000.0)]
    [InlineData(680.0, double.NaN, 900.0, 900.0)]
    public void ADragOnAPageThatNeedsMoreRoom_ChangesTheGeneralWidthOnlyBeyondWhatThePageNeeds(double general, double? needed, double dragged, double expected)
    {
        Assert.Equal(expected, PanelPlacement.GeneralWidthAfterDrag(general, needed, dragged));
    }

    [Fact]
    public void ABroadPanel_IsKeptWithinTheScreen()
    {
        var placement = PanelPlacement.Compute(1, 0, FullHd, Bar, new Size(4000, 640), MinimumHeight, Gap);

        Assert.Equal(FullHd.Width - (2 * Gap.Horizontal), placement.Panel.Width, precision: 6);
    }

    // A window wider than the screen is cut down by Windows, and the panel in it with it.
    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(0.5, 0.0)]
    public void TheWindowOfAPanelAsLargeAsTheScreen_StaysWithinTheWorkingArea_AndHoldsThePanel(double x, double y)
    {
        var placement = PanelPlacement.Compute(x, y, FullHd, Bar, new Size(4000, 4000), MinimumHeight, Gap);

        Assert.True(new Rect(FullHd).Contains(placement.Window));
        Assert.True(placement.Window.Contains(placement.Panel));
        Assert.True(placement.Window.Contains(placement.Bar));
    }

    [Fact]
    public void TheWindowOfASmallPanel_KeepsTheRoomForItsSwing()
    {
        var placement = PanelPlacement.Compute(0.5, 0.5, FullHd, Bar, new Size(680, 400), MinimumHeight, Gap);

        Assert.True(placement.Window.Width > placement.Panel.Width + 2);
        Assert.True(placement.Window.Height > placement.Panel.Height + 2);
    }

    [Fact]
    public void BarInTheOpen_GrowsToTheSideWithMoreRoom_AndStaysOnTheScreen()
    {
        // Left of the middle and a little above it: more room to the right and below.
        var placement = Compute(0.3, 0.4);

        Assert.Equal(PanelGrowth.Right, placement.Growth);
        Assert.False(placement.GrowsUp);
        Assert.Equal(placement.Bar.Top, placement.Panel.Top, precision: 6);
        Assert.True(placement.Panel.Bottom <= FullHd.Height - Gap.Vertical);
        Assert.True(placement.Panel.Height < Wanted.Height);
    }

    [Fact]
    public void Panel_IsNeverLowerThanItsPagesNeed_EvenIfItLeavesTheBarForThat()
    {
        // In the very middle there is not enough room on either side of the bar.
        var placement = PanelPlacement.Compute(0.5, 0.5, new Size(1280, 680), Bar, Wanted, MinimumHeight, Gap);

        Assert.Equal(MinimumHeight, placement.Panel.Height);
        Assert.True(placement.Panel.Top >= Gap.Vertical);
        Assert.True(placement.Panel.Bottom <= 680 - Gap.Vertical);
    }

    [Fact]
    public void Panel_IsAtLeastAsWideAsTheBar_AndNoWiderThanTheScreen()
    {
        var wideBar = new Size(900, 30);
        Assert.Equal(900, PanelPlacement.Compute(1, 0, FullHd, wideBar, Wanted, MinimumHeight, Gap).Panel.Width);

        var narrow = PanelPlacement.Compute(1, 0, new Size(600, 800), Bar, Wanted, MinimumHeight, Gap);
        Assert.Equal(600 - (2 * Gap.Horizontal), narrow.Panel.Width);
        Assert.Equal(Gap.Horizontal, narrow.Panel.Left);
    }

    [Fact]
    public void Window_HoldsTheBar_ThePanel_AndRoomForTheSwing()
    {
        var placement = Compute(1, 0);
        var swing = PanelPlacement.Overshoot * (Wanted.Height - Bar.Height);

        Assert.True(placement.Window.Contains(placement.Bar));
        // The room ends at the working area: a bar in the corner has the screen on two sides.
        Assert.True(placement.Window.Contains(placement.Panel.Inflate(swing).Intersect(new Rect(FullHd))));
        Assert.True(placement.Window.Left <= placement.Panel.Left - swing);
        Assert.True(placement.Window.Bottom >= placement.Panel.Bottom + swing);
    }

    private static PanelPlacement Compute(double x, double y) => PanelPlacement.Compute(x, y, FullHd, Bar, Wanted, MinimumHeight, Gap);

    [Fact]
    public void BelowTheIconInTheMenuBar_ThePanelHangsFromTheTopAndGrowsOutOfTheIcon()
    {
        var icon = new Rect(1500, 0, 24, 24);

        var placement = PanelPlacement.Compute(icon, FullHd, Wanted, MinimumHeight, Gap);

        Assert.Equal(icon, placement.Bar);
        Assert.False(placement.GrowsUp);
        Assert.Equal(PanelGrowth.Left, placement.Growth);
        Assert.Equal(icon.Right, placement.Panel.Right, precision: 6);
        Assert.Equal(Gap.Vertical, placement.Panel.Top, precision: 6);
        Assert.Equal(Wanted, placement.Panel.Size);
    }

    [Fact]
    public void BelowAnIconNearTheMiddle_ThePanelIsCentredOnIt()
    {
        var icon = new Rect(1000, 0, 24, 24);

        var placement = PanelPlacement.Compute(icon, FullHd, Wanted, MinimumHeight, Gap);

        Assert.Equal(PanelGrowth.BothSides, placement.Growth);
        Assert.Equal(icon.Center.X, placement.Panel.Center.X, precision: 6);
    }

    [Fact]
    public void WithoutTheGap_ABroadPanelReachesTheEdgesOfTheScreen()
    {
        var placement = PanelPlacement.Compute(1, 0, FullHd, Bar, new Size(4000, 4000), MinimumHeight, EdgeGap.None);

        Assert.Equal(FullHd.Width, placement.Panel.Width, precision: 6);
        Assert.Equal(0, placement.Panel.Left, precision: 6);
        Assert.Equal(0, placement.Panel.Top, precision: 6);
        Assert.Equal(FullHd.Height, placement.Panel.Bottom, precision: 6);
    }

    // The working area leaves out the taskbar, so a panel that fills it leaves the taskbar free.
    [Theory]
    [InlineData(1.0, 0.0)]
    [InlineData(0.0, 1.0)]
    [InlineData(0.5, 0.5)]
    public void InFullScreen_ThePanelFillsTheWorkingArea_ApartFromTheGap_WhereverTheBarIs(double x, double y)
    {
        var placement = PanelPlacement.FillArea(x, y, FullHd, Bar, Gap);

        Assert.Equal(new Rect(Gap.Horizontal, Gap.Vertical, FullHd.Width - (2 * Gap.Horizontal), FullHd.Height - (2 * Gap.Vertical)), placement.Panel);
        Assert.True(placement.FillsArea);
        Assert.True(placement.Panel.Contains(placement.Bar));
        Assert.True(new Rect(FullHd).Contains(placement.Window));
    }

    [Fact]
    public void InFullScreenWithoutTheGap_ThePanelIsTheWorkingArea()
    {
        var placement = PanelPlacement.FillArea(1, 0, FullHd, Bar, EdgeGap.None);

        Assert.Equal(new Rect(FullHd), placement.Panel);
        Assert.Equal(new Rect(FullHd), placement.Window);
    }

    // The head with the tabs stays on the side of the bar, as it does on a panel of the size the user chose.
    [Theory]
    [InlineData(1.0, 0.0, PanelGrowth.Left, false)]
    [InlineData(0.0, 1.0, PanelGrowth.Right, true)]
    [InlineData(0.5, 1.0, PanelGrowth.BothSides, true)]
    public void InFullScreen_ThePanelStillGrowsOutOfTheBar(double x, double y, PanelGrowth growth, bool growsUp)
    {
        var placement = PanelPlacement.FillArea(x, y, FullHd, Bar, Gap);

        Assert.Equal(Compute(x, y).Bar, placement.Bar);
        Assert.Equal(growth, placement.Growth);
        Assert.Equal(growsUp, placement.GrowsUp);
    }

    [Fact]
    public void BelowTheIconInTheMenuBar_AFullScreenPanelFillsTheWorkingArea()
    {
        var icon = new Rect(1500, 0, 24, 24);

        var placement = PanelPlacement.FillArea(icon, FullHd, Gap);

        Assert.Equal(icon, placement.Bar);
        Assert.False(placement.GrowsUp);
        Assert.Equal(new Rect(Gap.Horizontal, Gap.Vertical, FullHd.Width - (2 * Gap.Horizontal), FullHd.Height - (2 * Gap.Vertical)), placement.Panel);
    }

    // Unlike full screen, the width the user chose stays, and the panel stays at the side of the bar.
    [Theory]
    [InlineData(1.0, 0.0)]
    [InlineData(0.0, 1.0)]
    [InlineData(0.5, 0.5)]
    public void OverTheFullHeight_ThePanelReachesFromTopToBottom_AndKeepsItsWidth(double x, double y)
    {
        var chosen = Compute(x, y);

        var placement = chosen.OverFullHeight(Gap);

        Assert.Equal(new Rect(chosen.Panel.X, Gap.Vertical, Wanted.Width, FullHd.Height - (2 * Gap.Vertical)), placement.Panel);
        Assert.True(placement.FullHeight);
        Assert.False(placement.FillsArea);
        Assert.Equal((chosen.Bar, chosen.Growth, chosen.GrowsUp), (placement.Bar, placement.Growth, placement.GrowsUp));
        Assert.True(placement.Panel.Contains(placement.Bar));
        Assert.True(new Rect(FullHd).Contains(placement.Window));
    }

    [Theory]
    [InlineData(false, 700.0, 700.0)]
    [InlineData(false, null, 640.0)]
    [InlineData(true, 1040.0, 500.0)]
    [InlineData(true, null, 500.0)]
    public void OverTheFullHeight_DraggingTheCorner_KeepsTheChosenHeight(bool fullHeight, double? dragged, double expected)
    {
        Assert.Equal(expected, PanelPlacement.HeightAfterDrag(fullHeight, 500, dragged, 640));
    }

    [Fact]
    public void APanelOfTheSizeTheUserChose_DoesNotFillTheArea()
    {
        Assert.False(Compute(1, 0).FillsArea);
    }
}

using Avalonia;
using Meerkat.App.Overlay;

namespace Meerkat.App.Linux.Tests;

public sealed class ScreenGeometryTests
{
    // The second monitor of a pair, with a panel of the desktop along its bottom edge.
    private static readonly PixelRect Area = new(2560, 0, 2400, 1280);

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.05)]
    [InlineData(1.25)]
    public void TheBar_StaysInsideTheWorkingAreaAtEveryCorner(double scaling)
    {
        var bar = new Size(300, 28);
        var window = new Size(390, 200);
        foreach (var (x, y) in new[] { (0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0), (0.5, 0.5) })
        {
            var placed = ScreenGeometry.PlaceStatusBar(x, y, Area, scaling, window, bar);

            // The bar lies at the side of the window that faces the nearer edge of the screen.
            var placement = StatusBarPlacement.Compute(x, y, ScreenGeometry.ToUnits(Area, scaling), bar);
            var left = placed.X + (placement.GrowsLeft ? (window.Width - bar.Width) * scaling : 0);
            var top = placed.Y + (placement.GrowsUp ? (window.Height - bar.Height) * scaling : 0);
            Assert.InRange(left, Area.X - 1, Area.Right - (bar.Width * scaling) + 1);
            Assert.InRange(top, Area.Y - 1, Area.Bottom - (bar.Height * scaling) + 1);
        }
    }

    [Fact]
    public void WhereTheBarIs_DoesNotDependOnHowLargeItsCardsAre()
    {
        var bar = new Size(300, 28);
        var alone = ScreenGeometry.PlaceStatusBar(0.9, 0.9, Area, 1.25, bar, bar);
        var withCards = ScreenGeometry.PlaceStatusBar(0.9, 0.9, Area, 1.25, new Size(390, 200), bar);

        // The window grew to the left and upwards by what the cards need; the bar did not move.
        Assert.InRange(alone.X - withCards.X, (90 * 1.25) - 1, (90 * 1.25) + 1);
        Assert.InRange(alone.Y - withCards.Y, (172 * 1.25) - 1, (172 * 1.25) + 1);
    }

    [Fact]
    public void TheTopLeftOfTheBar_MatchesWhereItsWindowIsPlaced()
    {
        var bar = new Size(300, 28);
        var topLeft = ScreenGeometry.BarTopLeft(0.8, 0.2, ScreenGeometry.ToUnits(Area, 1.25), bar);
        var window = ScreenGeometry.PlaceStatusBar(0.8, 0.2, Area, 1.25, bar, bar);

        Assert.InRange(window.X, Area.X + (topLeft.X * 1.25) - 1, Area.X + (topLeft.X * 1.25) + 1);
        Assert.InRange(window.Y, Area.Y + (topLeft.Y * 1.25) - 1, Area.Y + (topLeft.Y * 1.25) + 1);
    }

    [Fact]
    public void ThePanel_IsDockedToTheRightEdgeAndNeverWiderThanTheScreen()
    {
        Assert.Equal(new PixelRect(Area.Right - 850, 0, 850, 1280), ScreenGeometry.DockRight(Area, 1.25, 680));
        Assert.Equal(Area, ScreenGeometry.DockRight(Area, 1.25, 4000));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.05)]
    [InlineData(101.0 / 96)]
    [InlineData(1.25)]
    public void ASizeInUnits_ComesOutAsTheWholeNumberOfPixelsMeant(double scaling)
    {
        for (var pixels = 1; pixels <= 4000; pixels++)
        {
            Assert.Equal(pixels, (int)(ScreenGeometry.ExactUnits(pixels, scaling) * scaling));
        }
    }
}

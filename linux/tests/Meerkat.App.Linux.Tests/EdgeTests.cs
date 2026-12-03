using Avalonia;
using Meerkat.Abstractions;
using Meerkat.App.Edge;
using Meerkat.App.Overlay;

namespace Meerkat.App.Linux.Tests;

public sealed class EdgeHoverTests
{
    private static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(1);

    private readonly FakeClock _clock = new();
    private readonly EdgeHover _hover;
    private readonly List<string> _events = [];

    public EdgeHoverTests()
    {
        _hover = new EdgeHover(_clock.After);
        _hover.ShowRequested += height => _events.Add($"show {height}");
        _hover.Moved += height => _events.Add($"move {height}");
        _hover.HideRequested += () => _events.Add("hide");
        _hover.OpenRequested += () => _events.Add("open");
    }

    [Fact]
    public void PassingByTheEdgeDoesNothing()
    {
        _hover.StripEntered(300);
        _clock.Pass(EdgeHover.ShowDelay - Moment);
        _hover.StripExited();
        _clock.Pass(TimeSpan.FromSeconds(10));

        Assert.Empty(_events);
    }

    [Fact]
    public void RestingAtTheEdgeShowsTheButtonAtTheHeightOfThePointerButOpensNothing()
    {
        _hover.StripEntered(300);
        _hover.StripMoved(320);
        _clock.Pass(EdgeHover.ShowDelay);

        Assert.Equal(["show 320"], _events);
        Assert.True(_hover.IsShown);

        // A pointer that is merely parked there gets rid of the button after a while.
        _clock.Pass(EdgeHover.ParkedTimeout);
        Assert.Equal(["show 320", "hide"], _events);

        // Moving again asks for it anew.
        _hover.StripMoved(400);
        _clock.Pass(EdgeHover.ShowDelay);
        Assert.Equal(["show 320", "hide", "show 400"], _events);
    }

    [Fact]
    public void TheButtonOpensOnlyForAPointerThatRestsOnIt()
    {
        Show();
        _hover.ButtonEntered();
        _hover.StripExited();
        _clock.Pass(EdgeHover.OpenDelay - Moment);
        Assert.DoesNotContain("open", _events);

        _clock.Pass(Moment);
        Assert.Equal(["show 300", "hide", "open"], _events);
        Assert.False(_hover.IsShown);
    }

    [Fact]
    public void LeavingTheButtonEarlyOpensNothingAndTakesItAway()
    {
        Show();
        _hover.StripExited();
        _hover.ButtonEntered();
        _clock.Pass(EdgeHover.OpenDelay - Moment);
        _hover.ButtonExited();
        _clock.Pass(EdgeHover.HideDelay - Moment);
        Assert.True(_hover.IsShown);

        _clock.Pass(TimeSpan.FromSeconds(10));
        Assert.Equal(["show 300", "hide"], _events);
    }

    [Fact]
    public void APointerThatSlipsOffAndComesBackKeepsTheButton()
    {
        Show();
        _hover.StripExited();
        _clock.Pass(EdgeHover.HideDelay - Moment);
        _hover.ButtonEntered();
        _clock.Pass(EdgeHover.OpenDelay);

        Assert.Equal(["show 300", "hide", "open"], _events);
    }

    [Fact]
    public void AClickOpensAtOnceAndOnlyWhileTheButtonIsThere()
    {
        _hover.Clicked();
        Assert.Empty(_events);

        Show();
        _hover.ButtonEntered();
        _hover.Clicked();
        _clock.Pass(TimeSpan.FromSeconds(10));
        Assert.Equal(["show 300", "hide", "open"], _events);
    }

    [Fact]
    public void TheButtonFollowsThePointerAlongTheEdge()
    {
        Show();
        _hover.StripMoved(500);

        Assert.Equal(["show 300", "move 500"], _events);
    }

    [Fact]
    public void APointerAlreadyThereWhenTheEdgeStartsToBeWatchedHasToLeaveFirst()
    {
        _hover.Arm();
        _hover.StripEntered(300);
        _clock.Pass(TimeSpan.FromSeconds(10));
        _hover.StripMoved(310);
        _clock.Pass(TimeSpan.FromSeconds(10));
        Assert.Empty(_events);

        _hover.StripExited();
        Show();
        Assert.Equal(["show 300"], _events);
    }

    [Fact]
    public void PeekingShowsTheButtonForAMomentAndWhatLiesUnderThePointerThenOpensNothing()
    {
        _hover.Arm();
        _hover.Peek(600);
        _hover.ButtonEntered();
        _hover.ButtonExited();
        _clock.Pass(EdgeHover.PeekDuration - Moment);
        Assert.Equal(["show 600"], _events);

        _clock.Pass(Moment);
        Assert.Equal(["show 600", "hide"], _events);
    }

    [Fact]
    public void ResettingCallsEverythingOff()
    {
        _hover.StripEntered(300);
        _hover.Reset();
        Show();
        _hover.ButtonEntered();
        _hover.Reset();
        _clock.Pass(TimeSpan.FromSeconds(10));

        Assert.Equal(["show 300", "hide"], _events);
    }

    private void Show()
    {
        _hover.StripEntered(300);
        _clock.Pass(EdgeHover.ShowDelay);
    }
}

public sealed class EdgeGeometryTests
{
    private static readonly ScreenInfo Left = Screen("left", 0, 0, 2560, 1440, 1.25, isPrimary: true);
    private static readonly ScreenInfo Right = Screen("right", 2560, 300, 1920, 1080, 1.0);

    [Fact]
    public void TheRightmostMonitorHasTheEdgeWhicheverIsPreferred()
    {
        Assert.Equal("right", EdgeGeometry.Outermost([Left, Right], preferred: null).Name);
        Assert.Equal("right", EdgeGeometry.Outermost([Right, Left], preferred: "left").Name);
        Assert.Equal("left", EdgeGeometry.Outermost([Left], preferred: "gone").Name);
    }

    [Fact]
    public void OfStackedMonitorsTheChosenOneThenThePrimaryOneThenTheTopmostHasTheEdge()
    {
        var upper = Screen("upper", 0, 0, 1920, 1080, 1.0);
        var lower = Screen("lower", 0, 1080, 1920, 1080, 1.0);

        Assert.Equal("upper", EdgeGeometry.Outermost([lower, upper], preferred: null).Name);
        Assert.Equal("lower", EdgeGeometry.Outermost([upper, lower], preferred: "lower").Name);
        Assert.Equal("lower", EdgeGeometry.Outermost([upper, lower with { IsPrimary = true }], preferred: null).Name);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    public void TheStripIsThinAtTheVeryEdgeAndLeavesTheCornersFree(double scaling)
    {
        var monitor = Screen("one", 100, 200, 1920, 1080, scaling) with { WorkingArea = new PixelRect(100, 200, 1920, 1036) };
        var strip = EdgeGeometry.Strip(monitor);

        Assert.Equal(EdgeGeometry.StripWidth, strip.Width);
        Assert.Equal(monitor.Bounds.Right, strip.Right);
        Assert.True(strip.Y >= monitor.WorkingArea.Y + 40);
        Assert.True(strip.Bottom <= monitor.WorkingArea.Bottom - 40);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(700)]
    [InlineData(5000)]
    public void TheButtonStandsBesideTheStripAndStaysOnTheScreen(int pointer)
    {
        var strip = EdgeGeometry.Strip(Right);
        var button = EdgeGeometry.Button(strip, Right.Scaling, pointer);

        Assert.Equal(strip.X, button.Right);
        Assert.True(button.Y >= strip.Y && button.Bottom <= strip.Bottom);
        Assert.True(Right.Bounds.Contains(button.TopLeft) && button.Bottom <= Right.Bounds.Bottom);
        if (pointer == 700)
        {
            Assert.Equal(pointer, button.Y + (button.Height / 2));
        }
    }

    [Fact]
    public void TheButtonGrowsWithTheScaling()
    {
        var button = EdgeGeometry.Button(EdgeGeometry.Strip(Left), Left.Scaling, 500);

        Assert.Equal(new PixelSize(50, 50), button.Size);
    }

    private static ScreenInfo Screen(string name, int x, int y, int width, int height, double scaling, bool isPrimary = false) =>
        new(name, new PixelRect(x, y, width, height), new PixelRect(x, y, width, height), scaling, isPrimary);
}

public sealed class EdgeAlertTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<string, DateTimeOffset?> NothingHidden = [];

    [Fact]
    public void TheDotTakesTheColourOfTheWorstNewsAndIsOutlinedForWhatIsKnown()
    {
        var statusBar = new StatusBarViewModel();
        statusBar.Update([Report(WidgetSeverity.Ok)], Now, string.Empty, notice: null);
        Assert.Equal(EdgeAttention.None, EdgeAttention.From(statusBar));

        var warning = new WidgetAlert(WidgetSeverity.Warning, "Getting full", string.Empty, Now);
        statusBar.Update([Report(WidgetSeverity.Warning, warning)], Now, string.Empty, notice: null);
        Assert.Equal(new EdgeAttention(WidgetSeverity.Warning), EdgeAttention.From(statusBar));

        var error = new WidgetAlert(WidgetSeverity.Error, "Down", string.Empty, Now);
        statusBar.Update([Report(WidgetSeverity.Error, error)], Now, string.Empty, notice: null);
        Assert.Equal(new EdgeAttention(WidgetSeverity.Error), EdgeAttention.From(statusBar));

        statusBar.DismissAllAlerts();
        Assert.Equal(new EdgeAttention(WidgetSeverity.Error, IsKnown: true), EdgeAttention.From(statusBar));
    }

    [Fact]
    public void AnAlertIsNewsOnceAndAgainOnlyAfterItWasGoneForAWhile()
    {
        var news = new AlertNews();
        var error = new WidgetAlert(WidgetSeverity.Error, "Down", "since noon", Now);
        var quietWarning = new WidgetAlert(WidgetSeverity.Warning, "Getting full", string.Empty, Now);
        var report = Report(WidgetSeverity.Error, quietWarning, error);

        // Only what would bring a card to the status bar is announced.
        Assert.Equal([error], news.Take([report], NothingHidden, Now));
        Assert.Empty(news.Take([report], NothingHidden, Now.AddMinutes(1)));

        // A connection that comes and goes is not announced over and over.
        Assert.Empty(news.Take([], NothingHidden, Now.AddMinutes(2)));
        Assert.Empty(news.Take([report], NothingHidden, Now.AddMinutes(3)));

        Assert.Empty(news.Take([], NothingHidden, Now.AddMinutes(4)));
        Assert.Equal([error], news.Take([report], NothingHidden, Now.AddMinutes(4) + AlertNews.Quiet));
    }

    [Fact]
    public void WhatWasPutAwayIsNotNewsUntilItsTimeIsOver()
    {
        var news = new AlertNews();
        var error = new WidgetAlert(WidgetSeverity.Error, "Down", string.Empty, Now);
        var report = Report(WidgetSeverity.Error, error);
        var hidden = new Dictionary<string, DateTimeOffset?> { [StatusBarViewModel.GetAlertKey("fake", error)] = Now.AddHours(1) };

        Assert.Empty(news.Take([report], hidden, Now));
        Assert.Equal([error], news.Take([report], NothingHidden, Now.AddHours(2)));
    }

    [Fact]
    public void ManyAlertsAtOnceMakeOneShortMessage()
    {
        var alerts = Enumerable.Range(1, 5)
            .Select(number => new WidgetAlert(WidgetSeverity.Error, $"Down {number}", string.Empty, Now))
            .ToList();

        Assert.Equal("Down 1\nDown 2\nDown 3\n+2 more", AlertNews.Describe(alerts));
    }

    private static WidgetReport Report(WidgetSeverity severity, params WidgetAlert[] alerts) =>
        new(new WidgetStatus("Fake", "1", severity), alerts, WidgetId: "fake");
}

using Meerkat.App.Animation;

namespace Meerkat.Views.Tests;

public class SpringTests
{
    private const double Frame = 1.0 / 60;

    [Fact]
    public void DampedFully_ArrivesWithoutGoingBeyond()
    {
        var spring = new Spring();
        var most = 0.0;
        for (var frame = 0; frame < 60; frame++)
        {
            spring.Advance(1, stiffness: 900, dampingRatio: 1, Frame);
            most = Math.Max(most, spring.Position);
        }

        Assert.True(spring.IsAtRest(1));
        Assert.True(most <= 1);
    }

    [Fact]
    public void DampedLess_SwingsALittleBeyond_AndComesBack()
    {
        var spring = new Spring();
        var most = 0.0;
        for (var frame = 0; frame < 90; frame++)
        {
            spring.Advance(1, stiffness: 380, dampingRatio: 0.75, Frame);
            most = Math.Max(most, spring.Position);
        }

        Assert.True(spring.IsAtRest(1));

        // As far as the window of the panel has room for.
        Assert.InRange(most, 1.01, 1.035);
    }

    [Fact]
    public void NewTarget_IsFollowedFromWhereTheValueIs_AtTheSpeedItHad()
    {
        var spring = new Spring();
        for (var frame = 0; frame < 6; frame++)
        {
            spring.Advance(1, stiffness: 380, dampingRatio: 0.75, Frame);
        }

        var position = spring.Position;
        Assert.True(spring.Velocity > 0);

        // Turned round: it still goes on a little before it comes back, instead of jumping.
        spring.Advance(0, stiffness: 900, dampingRatio: 1, Frame / 4);
        Assert.True(spring.Position > position);

        for (var frame = 0; frame < 60; frame++)
        {
            spring.Advance(0, stiffness: 900, dampingRatio: 1, Frame);
        }

        Assert.True(spring.IsAtRest(0));
    }

    [Fact]
    public void LateFrame_IsNotCaughtUpOnInOneLeap()
    {
        var spring = new Spring();

        spring.Advance(1, stiffness: 380, dampingRatio: 0.75, seconds: 10);

        Assert.True(spring.Position < 0.5);
    }
}

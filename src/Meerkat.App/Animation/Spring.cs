namespace Meerkat.App.Animation;

/// <summary>
/// A value that is pulled towards a target as by a spring. Unlike a movement with a fixed course it
/// has a speed, so a target that changes on the way is followed from where the value is and as fast as
/// it was going: nothing stops and starts anew.
/// </summary>
internal sealed class Spring
{
    // Small enough for the stiffest spring Meerkat uses to stay calm.
    private const double Step = 0.001;

    // A frame that came late is not caught up on in one leap.
    private const double LongestFrame = 0.05;

    private const double RestDistance = 0.001;
    private const double RestSpeed = 0.01;

    public double Position { get; private set; }

    /// <summary>In units of the position per second.</summary>
    public double Velocity { get; private set; }

    /// <summary>Puts the value somewhere, at rest.</summary>
    public void SnapTo(double position)
    {
        Position = position;
        Velocity = 0;
    }

    /// <summary>Lets time pass.</summary>
    /// <param name="stiffness">How hard the spring pulls; the higher, the faster the value arrives.</param>
    /// <param name="dampingRatio">1 arrives without going beyond the target, less swings beyond it and back.</param>
    public void Advance(double target, double stiffness, double dampingRatio, double seconds)
    {
        var damping = 2 * dampingRatio * Math.Sqrt(stiffness);
        for (var remaining = Math.Min(seconds, LongestFrame); remaining > 0; remaining -= Step)
        {
            var step = Math.Min(Step, remaining);
            Velocity += (((target - Position) * stiffness) - (Velocity * damping)) * step;
            Position += Velocity * step;
        }
    }

    public bool IsAtRest(double target) => Math.Abs(target - Position) < RestDistance && Math.Abs(Velocity) < RestSpeed;
}

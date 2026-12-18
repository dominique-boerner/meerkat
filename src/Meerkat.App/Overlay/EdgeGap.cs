namespace Meerkat.App.Overlay;

/// <summary>
/// The distance the status bar, its cards and the panel keep from the edges of the working area, in
/// device-independent units. The user can take it away, so that Meerkat goes right up to the edge.
/// </summary>
/// <param name="Horizontal">The distance from the left and the right edge.</param>
/// <param name="Vertical">The distance from the top and the bottom edge.</param>
public readonly record struct EdgeGap(double Horizontal, double Vertical)
{
    public static EdgeGap Standard { get; } = new(16, 12);

    public static EdgeGap None { get; } = new(0, 0);

    public static EdgeGap For(bool keepDistance) => keepDistance ? Standard : None;
}

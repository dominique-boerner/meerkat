using Meerkat.Platform;

namespace Meerkat.Views.Tests;

/// <summary>Stands in for the system, and remembers what the windows asked of it.</summary>
internal sealed class NoOverlayWindows : IOverlayWindows
{
    public List<OverlayWindowKind> Configured { get; } = [];

    public void Configure(nint window, OverlayWindowKind kind) => Configured.Add(kind);

    public void SetClickableArea(nint window, IReadOnlyList<PixelRectangle>? rectangles)
    {
    }
}

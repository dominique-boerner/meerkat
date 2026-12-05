using Avalonia.Controls;

namespace Meerkat.Screenshots;

/// <summary>
/// Implement this in a file of your own below Shots/, e.g. Shots/DockerShots.cs. Every class that does so
/// is found by itself; nothing has to be registered.
/// </summary>
public interface IShots
{
    IEnumerable<Shot> Shots();
}

/// <summary>One PNG.</summary>
/// <param name="Name">The file name without ".png", e.g. "docker-widget-crashed".</param>
/// <param name="Create">
/// Builds the view with its demo data. It runs on the UI thread of a fresh application that has the theme loaded.
/// A window is shown as it is, anything else is put on the background of the panel.
/// </param>
public sealed record Shot(string Name, Func<Control> Create)
{
    /// <summary>The width of the window in device independent units.</summary>
    public double Width { get; init; } = 460;

    /// <summary>The height of the window; without one the window is as high as its content.</summary>
    public double? Height { get; init; }

    /// <summary>The space around the view. Of no effect when <see cref="Create"/> returns a window.</summary>
    public double Margin { get; init; } = 12;

    /// <summary>
    /// Runs once the window is shown: load data (await viewModel.RefreshAsync()), move the mouse, focus a box,
    /// open a drop-down.
    /// </summary>
    public Func<Window, Task>? Prepare { get; init; }
}

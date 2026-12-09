namespace Meerkat.Platform;

/// <summary>A line of the menu of the icon; a separator where <paramref name="Title"/> is empty.</summary>
/// <param name="Run">What a click does; called on the UI thread.</param>
public sealed record MenuBarEntry(string Title, Action? Run = null, bool IsEnabled = true)
{
    public static MenuBarEntry Separator { get; } = new(string.Empty);

    public bool IsSeparator => Title.Length == 0;
}

/// <summary>
/// The icon of Meerkat in the menu bar of macOS, in place of the tray icon of the toolkit. A click on it opens
/// the panel right below it, as menus of the menu bar open, a right click shows the menu of the tray icon,
/// and its colour tells that something is broken. Systems whose tray is a corner of the taskbar have no such
/// icon; the tray icon of the toolkit serves them. Everything is to be called on the UI thread.
/// </summary>
public interface IMenuBarIcon : IDisposable
{
    /// <summary>The icon was clicked as such: with the left button and without the Control key.</summary>
    event EventHandler? Clicked;

    /// <summary>
    /// Where the icon is, in the coordinates windows are placed in, for the panel to open below it; null
    /// while it is not shown.
    /// </summary>
    PixelRectangle? Bounds { get; }

    /// <summary>Puts the icon into the menu bar.</summary>
    void Show();

    /// <summary>The menu a right click, or a click with the Control key, shows.</summary>
    void SetMenu(IReadOnlyList<MenuBarEntry> entries);

    /// <summary>
    /// Tells at a glance that something is broken, for as long as it is. The menu bar gives its icons their
    /// colour, so there is no room for a mark in a colour of its own: the whole icon takes that of an error.
    /// </summary>
    void SetBroken(bool isBroken);
}

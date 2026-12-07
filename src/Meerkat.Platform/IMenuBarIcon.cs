namespace Meerkat.Platform;

/// <summary>What the icon in the menu bar tells at a glance.</summary>
public enum MenuBarIconState
{
    /// <summary>Everything works, or nothing that broke is left to see.</summary>
    Normal,

    /// <summary>Something broke that the status bar would show as a card.</summary>
    Error,

    /// <summary>The user paused Meerkat: nothing is polled, so the icon has nothing to tell.</summary>
    Paused,
}

/// <summary>A line of the menu of the icon; a separator where <paramref name="Title"/> is empty.</summary>
/// <param name="Run">What a click does; called on the UI thread.</param>
/// <param name="Shortcut">The global shortcut that does the same, which the menu names beside the entry.</param>
public sealed record MenuBarEntry(string Title, Action? Run = null, bool IsEnabled = true, ShortcutGesture? Shortcut = null)
{
    public static MenuBarEntry Separator { get; } = new(string.Empty);

    public bool IsSeparator => Title.Length == 0;
}

/// <summary>
/// The icon of Meerkat in the menu bar of macOS. There it takes the place of the status bar on the screen:
/// a click opens the panel right below it, its colour says that something broke, and a right click shows
/// the menu. Systems whose tray is a corner of the taskbar have no such icon; the tray icon of the toolkit
/// serves them, beside the status bar. Everything is to be called on the UI thread.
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

    /// <param name="toolTip">What the icon says when the pointer rests on it.</param>
    void SetState(MenuBarIconState state, string toolTip);

    /// <summary>The menu a right click, or a click with the Control key, shows.</summary>
    void SetMenu(IReadOnlyList<MenuBarEntry> entries);
}

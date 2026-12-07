using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Meerkat.App.Overlay;
using Meerkat.App.Updates;
using Meerkat.Platform;

namespace Meerkat.App.Tray;

/// <summary>
/// The icon in the tray of the desktop with its menu. On macOS the menu bar holds an icon of its own
/// instead, which a click opens the panel with and which shows the same menu on a right click.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    // How much of the width of the icon the dot of a waiting update takes.
    private const double BadgeSizeRatio = 0.42;

    private static readonly Color Accent = Color.FromRgb(0x5B, 0xB6, 0xFF);

    private readonly OverlayState _state;
    private readonly UpdateViewModel _update;
    private readonly TrayIcon _trayIcon;
    private readonly NativeMenuItem _visibilityItem;
    private readonly NativeMenuItem _panelItem;
    private readonly NativeMenuItem _updateItem;
    private readonly NativeMenuItemSeparator _updateSeparator = new();
    private readonly IMenuBarIcon? _menuBarIcon;

    // Named after the icon's own color: the light icon is for a dark panel and vice versa.
    private readonly WindowIcon _lightIcon = LoadIcon("meerkat-tray-light.ico");
    private readonly WindowIcon _darkIcon = LoadIcon("meerkat-tray-dark.ico");
    private readonly WindowIcon _lightBadgedIcon = LoadIcon("meerkat-tray-light.ico", badged: true);
    private readonly WindowIcon _darkBadgedIcon = LoadIcon("meerkat-tray-dark.ico", badged: true);

    /// <param name="menuBarIcon">The icon in the menu bar of macOS, which takes the place of the tray icon; none elsewhere.</param>
    public TrayIconService(OverlayState state, UpdateViewModel update, IMenuBarIcon? menuBarIcon = null)
    {
        _state = state;
        _update = update;
        _menuBarIcon = menuBarIcon;
        _updateItem = CreateItem(string.Empty, _update.RunTrayAction);
        _panelItem = CreateItem(string.Empty, () => TogglePanelRequested?.Invoke(this, EventArgs.Empty));
        _visibilityItem = CreateItem(string.Empty, () => ToggleVisibilityRequested?.Invoke(this, EventArgs.Empty));

        var menu = new NativeMenu
        {
            Items =
            {
                new NativeMenuItem("MEERKAT") { IsEnabled = false },
                _updateItem,
                _updateSeparator,
                _panelItem,
                _visibilityItem,
                new NativeMenuItemSeparator(),
                CreateItem("Settings …", () => SettingsRequested?.Invoke(this, EventArgs.Empty)),
                new NativeMenuItemSeparator(),
                CreateItem("Exit", () => ExitRequested?.Invoke(this, EventArgs.Empty)),
            },
        };

        _trayIcon = new TrayIcon
        {
            Icon = SelectIcon(),
            ToolTipText = "Meerkat",
            Menu = menu,
        };

        // A single click: not every tray tells of a double one.
        _trayIcon.Clicked += (_, _) => TogglePanelRequested?.Invoke(this, EventArgs.Empty);
        if (_menuBarIcon is not null)
        {
            _menuBarIcon.Clicked += (_, _) => TogglePanelRequested?.Invoke(this, EventArgs.Empty);
            _menuBarIcon.Show();
        }
        else
        {
            TrayIcon.SetIcons(Application.Current!, [_trayIcon]);
        }

        if (Application.Current!.PlatformSettings is { } platform)
        {
            platform.ColorValuesChanged += OnColorValuesChanged;
        }

        _state.Changed += OnStateChanged;
        _update.PropertyChanged += OnUpdateChanged;
        OnUpdateChanged(this, EventArgs.Empty);
        OnStateChanged(this, EventArgs.Empty);
    }

    public event EventHandler? ToggleVisibilityRequested;

    public event EventHandler? TogglePanelRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler? ExitRequested;

    /// <summary>The menu of the icon, for tests.</summary>
    internal NativeMenu Menu => _trayIcon.Menu!;

    /// <summary>Whether the icon carries the dot of a waiting update, for tests.</summary>
    internal bool ShowsBadge => _trayIcon.Icon == _lightBadgedIcon || _trayIcon.Icon == _darkBadgedIcon;

    public void Dispose()
    {
        if (Application.Current is { } application)
        {
            if (application.PlatformSettings is { } platform)
            {
                platform.ColorValuesChanged -= OnColorValuesChanged;
            }

            _state.Changed -= OnStateChanged;
            _update.PropertyChanged -= OnUpdateChanged;

            // Hiding first removes the icon immediately instead of leaving a ghost behind.
            _trayIcon.IsVisible = false;
            TrayIcon.SetIcons(application, []);
        }

        _trayIcon.Dispose();
    }

    private static NativeMenuItem CreateItem(string header, Action onClick)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => onClick();
        return item;
    }

    /// <summary>
    /// The menu of the icon in the menu bar, as it is right now. It offers what the menu of the tray icon
    /// does, in the words of a Mac: its menus name the keys beside an entry, and an app is quit, not exited.
    /// Meerkat cannot be hidden there, as its icon stays; what the entry does is to pause it.
    /// </summary>
    internal IReadOnlyList<MenuBarEntry> MenuBarEntries =>
    [
        .. _update.TrayActionText is { } update
            ? new[] { new MenuBarEntry(update, _update.RunTrayAction, _update.IsReady || _update.IsAvailable), MenuBarEntry.Separator }
            : [],
        new MenuBarEntry(
            _state.IsPanelOpen ? "Close Panel" : "Open Panel",
            () => TogglePanelRequested?.Invoke(this, EventArgs.Empty),
            _state.IsVisible,
            GestureOf(_state.PanelHotkeyText)),
        new MenuBarEntry(
            _state.IsVisible ? "Pause Meerkat" : "Resume Meerkat",
            () => ToggleVisibilityRequested?.Invoke(this, EventArgs.Empty),
            Shortcut: GestureOf(_state.VisibilityHotkeyText)),
        MenuBarEntry.Separator,
        new MenuBarEntry("Settings…", () => SettingsRequested?.Invoke(this, EventArgs.Empty)),
        MenuBarEntry.Separator,
        new MenuBarEntry("Quit Meerkat", () => ExitRequested?.Invoke(this, EventArgs.Empty)),
    ];

    private static ShortcutGesture? GestureOf(string text) => ShortcutDisplay.TryParse(text, out var gesture) ? gesture : null;

    private void UpdateMenuBar() => _menuBarIcon?.SetMenu(MenuBarEntries);

    private static WindowIcon LoadIcon(string fileName, bool badged = false)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://Meerkat/Assets/{fileName}"));
        return badged ? new WindowIcon(AddBadge(stream)) : new WindowIcon(stream);
    }

    /// <summary>Draws the dot that marks a waiting update into the top right corner of a copy of the icon.</summary>
    internal static RenderTargetBitmap AddBadge(Stream iconFile)
    {
        using var icon = new Bitmap(iconFile);
        var size = icon.PixelSize;
        var withBadge = new RenderTargetBitmap(size);
        using var context = withBadge.CreateDrawingContext();
        context.DrawImage(icon, new Rect(0, 0, size.Width, size.Height));
        var radius = size.Width * BadgeSizeRatio / 2;
        context.DrawEllipse(new SolidColorBrush(Accent), null, new Point(size.Width - radius, radius), radius, radius);
        return withBadge;
    }

    private static string WithHotkey(string text, string hotkey) => hotkey.Length > 0 ? $"{text} ({hotkey})" : text;

    private WindowIcon SelectIcon()
    {
        var light = Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Light;
        return (light, _update.HasUpdate) switch
        {
            (true, true) => _darkBadgedIcon,
            (true, false) => _darkIcon,
            (false, true) => _lightBadgedIcon,
            (false, false) => _lightIcon,
        };
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues e) => _trayIcon.Icon = SelectIcon();

    // The entry offers what is next for an update: to download it, or to install it. While it downloads
    // the entry only tells so.
    private void OnUpdateChanged(object? sender, EventArgs e)
    {
        var action = _update.TrayActionText;
        _updateItem.Header = action ?? string.Empty;
        _updateItem.IsVisible = action is not null;
        _updateItem.IsEnabled = _update.IsReady || _update.IsAvailable;
        _updateSeparator.IsVisible = action is not null;
        _trayIcon.Icon = SelectIcon();
        UpdateMenuBar();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        _visibilityItem.Header = WithHotkey(_state.IsVisible ? "Hide Meerkat" : "Show Meerkat", _state.VisibilityHotkeyText);
        _panelItem.Header = WithHotkey(_state.IsPanelOpen ? "Close panel" : "Open panel", _state.PanelHotkeyText);
        _panelItem.IsEnabled = _state.IsVisible;
        UpdateMenuBar();
    }
}

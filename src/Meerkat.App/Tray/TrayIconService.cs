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
/// The icon in the tray of the desktop with its menu. Where the platform has an icon in the menu bar, as on
/// macOS, that one stands in for it: a click opens the panel, and a right click shows the same menu. The
/// icon also tells that something is broken, for as long as it is: nothing else of Meerkat does while the
/// status bar is switched off and the notification is gone.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    // How much of the width of the icon its dot takes.
    private const double BadgeSizeRatio = 0.42;

    /// <summary>The colour of the dot that marks a waiting update.</summary>
    internal static readonly Color Accent = Color.FromRgb(0x5B, 0xB6, 0xFF);

    /// <summary>The colour of the dot that marks an error: the one the chip of a broken widget has.</summary>
    internal static readonly Color Danger = Color.FromRgb(0xFF, 0x6B, 0x6B);

    private readonly OverlayState _state;
    private readonly UpdateViewModel _update;
    private readonly TrayIcon _trayIcon;
    private readonly NativeMenuItem _visibilityItem;
    private readonly NativeMenuItem _panelItem;
    private readonly NativeMenuItem _updateItem;
    private readonly NativeMenuItemSeparator _updateSeparator = new();
    private readonly IMenuBarIcon? _menuBarIcon;

    // What each entry of the menu does, for the menu of the icon in the menu bar, which is not one of the toolkit.
    private readonly Dictionary<NativeMenuItem, Action> _actions = [];

    // Named after the icon's own color: the light icon is for a dark panel and vice versa.
    private readonly WindowIcon _lightIcon = LoadIcon("meerkat-tray-light.ico");
    private readonly WindowIcon _darkIcon = LoadIcon("meerkat-tray-dark.ico");
    private readonly WindowIcon _lightBadgedIcon = LoadIcon("meerkat-tray-light.ico", Accent);
    private readonly WindowIcon _darkBadgedIcon = LoadIcon("meerkat-tray-dark.ico", Accent);
    private readonly WindowIcon _lightBrokenIcon = LoadIcon("meerkat-tray-light.ico", Danger);
    private readonly WindowIcon _darkBrokenIcon = LoadIcon("meerkat-tray-dark.ico", Danger);

    // A Mac quits its applications, and its menus name the one that is quit.
    private static readonly string ExitText = OperatingSystem.IsMacOS() ? "Quit Meerkat" : "Exit";

    private bool _isBroken;

    /// <param name="menuBarIcon">The icon in the menu bar, which takes the place of the tray icon; none where the platform has none.</param>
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
                CreateItem(ExitText, () => ExitRequested?.Invoke(this, EventArgs.Empty)),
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
            // The tray icon of the toolkit shows its menu on every click there, so it is not shown at all.
            _menuBarIcon.Clicked += (_, _) => PanelRequestedFromIcon?.Invoke(this, EventArgs.Empty);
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

    /// <summary>The icon in the menu bar was clicked: the panel is to open below it, or to close.</summary>
    public event EventHandler? PanelRequestedFromIcon;

    public event EventHandler? SettingsRequested;

    public event EventHandler? ExitRequested;

    /// <summary>The menu of the icon, for tests.</summary>
    internal NativeMenu Menu => _trayIcon.Menu!;

    /// <summary>Whether the icon carries the dot of a waiting update, for tests.</summary>
    internal bool ShowsBadge => _trayIcon.Icon == _lightBadgedIcon || _trayIcon.Icon == _darkBadgedIcon;

    /// <summary>Whether the icon carries the dot of an error, for tests.</summary>
    internal bool ShowsError => _trayIcon.Icon == _lightBrokenIcon || _trayIcon.Icon == _darkBrokenIcon;

    // Hidden, the widgets rest: what they said last may be over, so the icon does not repeat it.
    private bool TellsOfAnError => _isBroken && _state.IsVisible;

    /// <summary>Takes over whether a widget reports an error, for the icon to tell it.</summary>
    public void SetBroken(bool isBroken)
    {
        if (_isBroken != isBroken)
        {
            _isBroken = isBroken;
            UpdateIcon();
        }
    }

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

    private NativeMenuItem CreateItem(string header, Action onClick)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => onClick();
        _actions[item] = onClick;
        return item;
    }

    /// <summary>The menu of the icon in the menu bar: the same as that of the tray icon, as it is right now.</summary>
    internal IReadOnlyList<MenuBarEntry> MenuBarEntries => [.. _trayIcon.Menu!.Items.SelectMany<NativeMenuItemBase, MenuBarEntry>(item => item switch
    {
        NativeMenuItemSeparator { IsVisible: true } => [MenuBarEntry.Separator],
        NativeMenuItem { IsVisible: true } entry and not NativeMenuItemSeparator =>
            [new MenuBarEntry(entry.Header ?? string.Empty, _actions.GetValueOrDefault(entry), entry.IsEnabled)],
        _ => [],
    })];

    private void UpdateMenuBar() => _menuBarIcon?.SetMenu(MenuBarEntries);

    private static WindowIcon LoadIcon(string fileName, Color? badge = null)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://Meerkat/Assets/{fileName}"));
        return badge is { } colour ? new WindowIcon(AddBadge(stream, colour)) : new WindowIcon(stream);
    }

    /// <summary>Draws a dot into the top right corner of a copy of the icon: the mark of a waiting update, or of an error.</summary>
    internal static RenderTargetBitmap AddBadge(Stream iconFile, Color colour)
    {
        using var icon = new Bitmap(iconFile);
        var size = icon.PixelSize;
        var withBadge = new RenderTargetBitmap(size);
        using var context = withBadge.CreateDrawingContext();
        context.DrawImage(icon, new Rect(0, 0, size.Width, size.Height));
        var radius = size.Width * BadgeSizeRatio / 2;
        context.DrawEllipse(new SolidColorBrush(colour), null, new Point(size.Width - radius, radius), radius, radius);
        return withBadge;
    }

    private static string WithHotkey(string text, string hotkey) => hotkey.Length > 0 ? $"{text} ({hotkey})" : text;

    private WindowIcon SelectIcon()
    {
        var light = Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Light;

        // The icon has room for one dot, and what is broken matters more than what is new. The update is
        // still offered in the menu.
        if (TellsOfAnError)
        {
            return light ? _darkBrokenIcon : _lightBrokenIcon;
        }

        return (light, _update.HasUpdate) switch
        {
            (true, true) => _darkBadgedIcon,
            (true, false) => _darkIcon,
            (false, true) => _lightBadgedIcon,
            (false, false) => _lightIcon,
        };
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues e) => _trayIcon.Icon = SelectIcon();

    private void UpdateIcon()
    {
        _trayIcon.Icon = SelectIcon();
        _menuBarIcon?.SetBroken(TellsOfAnError);
    }

    // The entry offers what is next for an update: to download it, or to install it. While it downloads
    // the entry only tells so.
    private void OnUpdateChanged(object? sender, EventArgs e)
    {
        var action = _update.TrayActionText;
        _updateItem.Header = action ?? string.Empty;
        _updateItem.IsVisible = action is not null;
        _updateItem.IsEnabled = _update.IsReady || _update.IsAvailable;
        _updateSeparator.IsVisible = action is not null;
        UpdateIcon();
        UpdateMenuBar();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        _visibilityItem.Header = WithHotkey(_state.IsVisible ? "Hide Meerkat" : "Show Meerkat", _state.VisibilityHotkeyText);
        _panelItem.Header = WithHotkey(_state.IsPanelOpen ? "Close panel" : "Open panel", _state.PanelHotkeyText);
        _panelItem.IsEnabled = _state.IsVisible;
        UpdateIcon();
        UpdateMenuBar();
    }
}

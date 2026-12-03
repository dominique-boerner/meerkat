using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;

namespace Meerkat.App.Tray;

/// <summary>The icon in the tray of the desktop with its menu, and the messages Meerkat shows next to it.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly OverlayState _state;
    private readonly ErrorLog _errorLog;
    private readonly TrayIcon _trayIcon;
    private readonly NativeMenuItem _visibilityItem;
    private readonly NativeMenuItem _panelItem;

    // Named after the icon's own color: the light icon is for a dark panel and vice versa.
    private readonly WindowIcon _lightIcon = LoadIcon("meerkat-tray-light.ico");
    private readonly WindowIcon _darkIcon = LoadIcon("meerkat-tray-dark.ico");

    public TrayIconService(OverlayState state, ErrorLog errorLog)
    {
        _state = state;
        _errorLog = errorLog;
        _panelItem = CreateItem(string.Empty, () => TogglePanelRequested?.Invoke(this, EventArgs.Empty));
        _visibilityItem = CreateItem(string.Empty, () => ToggleVisibilityRequested?.Invoke(this, EventArgs.Empty));

        var menu = new NativeMenu
        {
            Items =
            {
                new NativeMenuItem("MEERKAT") { IsEnabled = false },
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

        // A tray of Linux reports a single click; there is no double click.
        _trayIcon.Clicked += (_, _) => TogglePanelRequested?.Invoke(this, EventArgs.Empty);
        TrayIcon.SetIcons(Application.Current!, [_trayIcon]);

        if (Application.Current!.PlatformSettings is { } platform)
        {
            platform.ColorValuesChanged += OnColorValuesChanged;
        }

        _state.Changed += OnStateChanged;
        OnStateChanged(this, EventArgs.Empty);
    }

    public event EventHandler? ToggleVisibilityRequested;

    public event EventHandler? TogglePanelRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler? ExitRequested;

    /// <summary>The menu of the icon, for tests.</summary>
    internal NativeMenu Menu => _trayIcon.Menu!;

    public async void ShowWarning(string message)
    {
        try
        {
            await DesktopNotifier.NotifyAsync("Meerkat", message);
        }
        catch (Exception exception)
        {
            // Without a notification service the message is at least kept.
            _errorLog.Write($"Showing a message failed: {message}", exception);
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

    private static WindowIcon LoadIcon(string fileName)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://Meerkat/Assets/{fileName}"));
        return new WindowIcon(stream);
    }

    private static string WithHotkey(string text, string hotkey) => hotkey.Length > 0 ? $"{text} ({hotkey})" : text;

    private WindowIcon SelectIcon() =>
        Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Light ? _darkIcon : _lightIcon;

    private void OnColorValuesChanged(object? sender, PlatformColorValues e) => _trayIcon.Icon = SelectIcon();

    private void OnStateChanged(object? sender, EventArgs e)
    {
        _visibilityItem.Header = WithHotkey(_state.IsVisible ? "Hide Meerkat" : "Show Meerkat", _state.VisibilityHotkeyText);
        _panelItem.Header = WithHotkey(_state.IsPanelOpen ? "Close panel" : "Open panel", _state.PanelHotkeyText);
        _panelItem.IsEnabled = _state.IsVisible;
    }
}

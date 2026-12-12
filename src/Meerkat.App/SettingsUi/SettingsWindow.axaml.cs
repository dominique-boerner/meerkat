using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Meerkat.App.Settings;

namespace Meerkat.App.SettingsUi;

public partial class SettingsWindow : Window
{
    private IDisposable? _hotkeySuspension;
    private Control? _resizeGrip;
    private PixelPoint _resizeStartCursor;
    private Size _resizeStartSize;

    /// <summary>
    /// Whether what changes in the window shows its way, as a switch that slides. Off where the system
    /// asks for no motion: there everything is at once where it belongs.
    /// </summary>
    public bool IsAnimated
    {
        get => Classes.Contains("animated");
        set => Classes.Set("animated", value);
    }

    public SettingsWindow()
    {
        InitializeComponent();
        IsAnimated = true;
        MinWidth = OverlaySettings.MinimumSettingsWidth;
        MinHeight = OverlaySettings.MinimumSettingsHeight;
        TitleBar.PointerPressed += OnTitleBarPressed;
        Closed += (_, _) => ResumeHotkeys();

        // The field for the address of a list is there to be typed into, so the cursor is in it as it appears.
        NewPluginList.AttachedToVisualTree += (_, _) => FocusNewPluginList();
        AddPluginListRow.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                FocusNewPluginList();
            }
        };

        // Another page starts at its top, and a recording does not go on out of sight.
        DataContextChanged += (_, _) => ResumeHotkeys();

        // The window has no frame of the system to drag, so its right and lower edge are its own.
        foreach (var grip in new Control[] { ResizeRight, ResizeBottom, ResizeCorner })
        {
            grip.PointerPressed += OnResizePressed;
            grip.PointerMoved += OnResizeMoved;
            grip.PointerReleased += (_, _) => EndResize();
            grip.PointerCaptureLost += (_, _) => EndResize();
        }
    }

    /// <summary>Raised once the user let go of an edge: the size is the one to remember.</summary>
    public event EventHandler? SizeCommitted;

    /// <summary>Sets the size the window opens at, which is the one the user left it at.</summary>
    public void Restore(double width, double height) => Resize(width, height);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // A field that records a hotkey keeps Esc for itself; anywhere else it closes the window.
        if (e.Key == Key.Escape && !e.Handled && _hotkeySuspension is null)
        {
            e.Handled = true;
            Close();
        }
    }

    private void FocusNewPluginList()
    {
        if (NewPluginList.IsEffectivelyVisible)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => NewPluginList.Focus());
        }
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnResizePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control grip && e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
        {
            _resizeGrip = grip;
            _resizeStartCursor = ScreenPoint(e);
            _resizeStartSize = Bounds.Size;
            e.Handled = true;
        }
    }

    private void OnResizeMoved(object? sender, PointerEventArgs e)
    {
        if (_resizeGrip is null)
        {
            return;
        }

        // Measured against the screen: the edge that is dragged moves with the window.
        var moved = ScreenPoint(e) - _resizeStartCursor;
        Resize(
            ReferenceEquals(_resizeGrip, ResizeBottom) ? _resizeStartSize.Width : _resizeStartSize.Width + (moved.X / DesktopScaling),
            ReferenceEquals(_resizeGrip, ResizeRight) ? _resizeStartSize.Height : _resizeStartSize.Height + (moved.Y / DesktopScaling));
    }

    // Also reached when the drag is cut short, for example by switching to another window.
    private void EndResize()
    {
        if (_resizeGrip is not null)
        {
            _resizeGrip = null;
            SizeCommitted?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Never smaller than its pages need, and never larger than the screen has room for.</summary>
    private void Resize(double width, double height)
    {
        var room = (Screens.ScreenFromWindow(this) ?? Screens.Primary) is { } screen
            ? screen.WorkingArea.Size.ToSize(screen.Scaling)
            : Size.Infinity;
        Width = Math.Max(MinWidth, Math.Min(width, room.Width));
        Height = Math.Max(MinHeight, Math.Min(height, room.Height));
    }

    private PixelPoint ScreenPoint(PointerEventArgs e) => this.PointToScreen(e.GetPosition(this));

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    // All Meerkat found in a plugin, which the page only names in part.
    private void OnCopyAbilitiesClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PluginViewModel plugin })
        {
            _ = Clipboard?.SetTextAsync(plugin.AbilitiesFullList);
        }
    }

    // Copied as it stands on the page, so that a report names the version, the system and the runtime.
    private void OnCopyVersionClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel)
        {
            _ = Clipboard?.SetTextAsync(viewModel.VersionLine);
        }
    }

    // Meerkat's own hotkeys must not act while the user presses a combination for one of them.
    private void OnHotkeyRecordingStarted(object? sender, EventArgs e) =>
        _hotkeySuspension ??= (DataContext as SettingsViewModel)?.SuspendHotkeys?.Invoke();

    private void OnHotkeyRecordingStopped(object? sender, EventArgs e) => ResumeHotkeys();

    private void ResumeHotkeys()
    {
        _hotkeySuspension?.Dispose();
        _hotkeySuspension = null;
    }
}

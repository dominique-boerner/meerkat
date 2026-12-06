using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Meerkat.Abstractions;
using Meerkat.App.Animation;
using Meerkat.Platform;

namespace Meerkat.App.Overlay;

/// <summary>
/// The panel with the widget pages. It is what the status bar grows into: it starts as large as the bar
/// and where the bar is, with the chips of the bar as its tabs, and shrinks back into it. Unlike the bar
/// it is a regular window that takes focus.
/// </summary>
public partial class PanelWindow : Window
{
    // How far the pointer has to move before a press on a tab becomes a drag.
    private const double DragThreshold = 4;

    // The line around the panel, which the bar does not have.
    private const double Edge = 1;

    // How much the opening swings; see PanelPlacement.Overshoot for the room this needs.
    private const double Spring = 0.9;

    // What the bar does not show comes in once the panel has grown this far, the page a little later.
    private const double HeadFadeStart = 0.3;
    private const double HeadFadeEnd = 0.7;
    private const double PageFadeStart = 0.7;

    // The bar is not quite opaque even at full opacity; see Overlay.Surface.
    private const double BarSurfaceOpacity = 0.95;

    private static readonly TimeSpan OpenDuration = TimeSpan.FromMilliseconds(340);
    private static readonly TimeSpan CloseDuration = TimeSpan.FromMilliseconds(190);

    private readonly IOverlayWindows _overlayWindows;
    private readonly ISystemAnimations _animations;
    private readonly Tween _tween = new();

    // Identifies the most recent animation, so that a superseded one does not hide a panel that was reopened.
    private int _animationVersion;

    // Where the panel starts and where it ends, in units from the top left corner of the window.
    private Rect _bar = new(0, 0, 200, 30);
    private Rect _panel = new(0, 0, 680, 640);
    private PanelGrowth _growth = PanelGrowth.Left;
    private bool _growsUp;

    // From 0, the bar, to 1, the open panel; a little beyond while it swings.
    private double _progress;
    private bool _isSettled;

    private bool _resizing;
    private PixelPoint _resizeStartCursor;
    private Size _resizeStartSize;

    private WidgetEntryViewModel? _dragCandidate;
    private ItemsControl? _dragTabs;
    private Point _dragStart;

    public PanelWindow(IOverlayWindows overlayWindows, ISystemAnimations animations)
    {
        _overlayWindows = overlayWindows;
        _animations = animations;
        InitializeComponent();

        // The buttons take the pointer events themselves, so the tabs listen before they do.
        foreach (var tabs in new[] { StatusTabs, PlainTabs })
        {
            tabs.AddHandler(PointerPressedEvent, OnTabsPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            tabs.AddHandler(PointerMovedEvent, OnTabsPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
            tabs.AddHandler(PointerReleasedEvent, OnTabsPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
            tabs.PointerCaptureLost += (_, _) => EndTabDrag();
        }

        // The thumb marks the pointer events it handles, and its own drag events do not say where the pointer is.
        ResizeThumb.AddHandler(PointerPressedEvent, OnResizePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.AddHandler(PointerMovedEvent, OnResizeMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.AddHandler(PointerReleasedEvent, OnResizeReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.PointerCaptureLost += (_, _) => EndResize();
        ResizeThumb.DoubleTapped += OnResizeReset;

        // The head is measured only once the window is shown; the page takes what the head leaves.
        Header.SizeChanged += (_, _) => Apply();
        Apply();
    }

    /// <summary>
    /// Raised when the user presses Escape. Losing the focus does not dismiss the panel: it is meant to stay
    /// next to the work it informs about.
    /// </summary>
    public event EventHandler? Dismissed;

    /// <summary>
    /// Raised when the panel has shrunk back to the size of the status bar and is about to disappear, for
    /// the bar to take its place again.
    /// </summary>
    public event EventHandler? Collapsed;

    /// <summary>
    /// Raised while the user drags the free corner of the panel, with the requested size in
    /// device-independent units; null asks for the default size.
    /// </summary>
    public event EventHandler<Size?>? SizeRequested;

    /// <summary>Raised when the user finished resizing, so the size can be saved.</summary>
    public event EventHandler? SizeCommitted;

    /// <summary>The values of <see cref="WidgetEntryViewModel.Badge"/> that show a badge, for the markup.</summary>
    public static WidgetSeverity WarningBadge => WidgetSeverity.Warning;

    public static WidgetSeverity ErrorBadge => WidgetSeverity.Error;

    /// <summary>The opacity of the status bar. The panel starts with it and is opaque once it has grown.</summary>
    public double BarOpacity { get; set; } = 1;

    /// <summary>From 0, as large as the status bar, to 1, open; for tests.</summary>
    internal double Progress => _progress;

    /// <summary>
    /// Says where the panel grows from and to, and moves the window there. An open panel is where it
    /// belongs at once.
    /// </summary>
    /// <param name="workingArea">The working area the placement is relative to, in pixels of the screen.</param>
    public void Place(PanelPlacement placement, PixelRect workingArea, double scaling)
    {
        var window = ScreenGeometry.ToPixels(placement.Window, workingArea, scaling);

        // The size is in units of the monitor the window is on, so the window goes there first.
        Position = window.Position;
        Width = ScreenGeometry.ExactUnits(window.Width, RenderScaling);
        Height = ScreenGeometry.ExactUnits(window.Height, RenderScaling);
        Position = window.Position;

        _bar = placement.Bar.Translate(-(Vector)placement.Window.TopLeft);
        _panel = placement.Panel.Translate(-(Vector)placement.Window.TopLeft);
        _growth = placement.Growth;
        _growsUp = placement.GrowsUp;

        // The head lies at the edge the bar is at, and the corner to drag at the one that faces the screen.
        DockPanel.SetDock(Header, _growsUp ? Dock.Bottom : Dock.Top);
        ResizeThumb.HorizontalAlignment = _growth == PanelGrowth.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ResizeThumb.VerticalAlignment = _growsUp ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        ResizeThumb.Cursor = new Cursor((_growth == PanelGrowth.Left) == _growsUp
            ? StandardCursorType.TopLeftCorner
            : StandardCursorType.TopRightCorner);

        Apply();
        if (_isSettled)
        {
            LimitClicksToThePanel();
        }
    }

    /// <summary>Shows the panel, growing it out of the status bar.</summary>
    public void Open()
    {
        _animationVersion++;
        if (!IsVisible)
        {
            // Start as the bar; without this the panel would flash at its full size for one frame.
            _tween.Stop();
            _progress = 0;
            Apply();
        }

        // While it moves, the panel is drawn anywhere in the window.
        Settle(false);
        var position = Position;
        Show();

        // Keeps the panel out of the task switcher; it is reached through the hotkey and the tray instead.
        if (Handle is { } handle)
        {
            _overlayWindows.Configure(handle, OverlayWindowKind.Panel);
        }

        // The system may have placed the window itself when it appeared.
        Position = position;
        Activate();

        var start = _progress;
        Animate(OpenDuration, time => start + ((1 - start) * SwingOut(time)), () => Settle(true));
    }

    /// <summary>Shrinks the panel back into the status bar and hides it afterwards.</summary>
    public void Dismiss(bool animated)
    {
        var version = ++_animationVersion;
        Settle(false);
        if (!animated)
        {
            _tween.Stop();
            Collapse();
            return;
        }

        // Faster than the opening and without the swing: what goes away should not ask for attention.
        var start = _progress;
        Animate(CloseDuration, time => start * (1 - EaseInOut(time)), () =>
        {
            if (version == _animationVersion)
            {
                Collapse();
            }
        });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismissed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Collapse()
    {
        _progress = 0;
        Apply();

        // The bar is back before the panel is gone, so that there is no moment without either.
        Collapsed?.Invoke(this, EventArgs.Empty);
        Hide();
    }

    private void Animate(TimeSpan duration, Func<double, double> progressAt, Action completed) => _tween.Start(
        // Without a duration the panel is where it belongs at once: for whoever turned animations off.
        _animations.AreEnabled ? duration : TimeSpan.Zero,
        time =>
        {
            _progress = progressAt(time);
            Apply();
        },
        completed);

    // Goes a little beyond the end and comes back, as something that was let go of would.
    private static double SwingOut(double time)
    {
        // Said outright, as the sum below does not come out as exactly nothing.
        if (time <= 0)
        {
            return 0;
        }

        var rest = time - 1;
        return 1 + ((Spring + 1) * rest * rest * rest) + (Spring * rest * rest);
    }

    private static double EaseInOut(double time) =>
        time < 0.5 ? 4 * time * time * time : 1 - (Math.Pow((-2 * time) + 2, 3) / 2);

    /// <summary>Gives the panel the place and the look that belong to how far it has grown.</summary>
    private void Apply()
    {
        var progress = _progress;
        var rectangle = new Rect(
            Mix(_bar.X, _panel.X, progress),
            Mix(_bar.Y, _panel.Y, progress),
            Math.Max(0, Mix(_bar.Width, _panel.Width, progress)),
            Math.Max(0, Mix(_bar.Height, _panel.Height, progress)));
        PanelRoot.Margin = new Thickness(rectangle.X, rectangle.Y, 0, 0);
        PanelRoot.Width = rectangle.Width;
        PanelRoot.Height = rectangle.Height;

        // The page is laid out once, for the open panel, and shows as much of itself as the panel has grown.
        var head = Header.Bounds.Height > 0 ? Header.Bounds.Height : _bar.Height - (2 * Edge);
        var page = new Size(Math.Max(0, _panel.Width - (2 * Edge)), Math.Max(0, _panel.Height - (2 * Edge) - head));
        var room = new Size(Math.Max(0, rectangle.Width - (2 * Edge)), Math.Max(0, rectangle.Height - (2 * Edge) - head));
        Body.Width = page.Width;
        Body.Height = page.Height;
        Canvas.SetLeft(Body, _growth switch
        {
            PanelGrowth.Left => room.Width - page.Width,
            PanelGrowth.BothSides => (room.Width - page.Width) / 2,
            _ => 0,
        });
        Canvas.SetTop(Body, _growsUp ? room.Height - page.Height : 0);

        var shown = Math.Clamp(progress, 0, 1);
        var headShown = Math.Clamp((shown - HeadFadeStart) / (HeadFadeEnd - HeadFadeStart), 0, 1);
        var pageShown = Math.Clamp((shown - PageFadeStart) / (1 - PageFadeStart), 0, 1);
        PlainPart.Opacity = headShown;
        HeaderButtons.Opacity = headShown;
        ResizeThumb.Opacity = pageShown;
        Body.Opacity = pageShown;

        // What cannot be seen yet must not be clicked either.
        HeaderButtons.IsHitTestVisible = headShown > 0;
        BodyHost.IsHitTestVisible = pageShown > 0;

        // The animal stands up as the panel opens, and ducks again as it closes.
        Logo.Raised = shown;
        PanelRoot.Opacity = Mix(Math.Clamp(BarOpacity, 0, 1) * BarSurfaceOpacity, 1, Math.Clamp(shown / HeadFadeStart, 0, 1));
    }

    private static double Mix(double from, double to, double progress) => from + ((to - from) * progress);

    private void Settle(bool isSettled)
    {
        _isSettled = isSettled;
        if (isSettled)
        {
            LimitClicksToThePanel();
        }
        else if (Handle is { } handle)
        {
            _overlayWindows.SetClickableArea(handle, null);
        }
    }

    // Around the panel the window is empty; clicks there belong to what lies below.
    private void LimitClicksToThePanel()
    {
        if (Handle is { } handle)
        {
            var pixels = PixelRect.FromRect(_panel, RenderScaling);
            _overlayWindows.SetClickableArea(handle, [new PixelRectangle(pixels.X, pixels.Y, pixels.Width, pixels.Height)]);
        }
    }

    // The handle the system knows the window by; a window that was closed has none.
    private nint? Handle => TryGetPlatformHandle()?.Handle;

    // A tab is a button: a click selects the widget. Pressing and moving it drags it to a new place instead;
    // taking the pointer capture away from the button is what keeps the drag from ending in a click.
    private void OnTabsPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not ItemsControl tabs || !e.GetCurrentPoint(tabs).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragTabs = tabs;
        _dragCandidate = FindTab(e.Source as StyledElement);
        _dragStart = e.GetPosition(tabs);
    }

    // A tab with chips holds elements whose data are the chips; the tab is the nearest one that is a widget's.
    private static WidgetEntryViewModel? FindTab(StyledElement? element)
    {
        for (; element is not null; element = element.Parent)
        {
            if (element.DataContext is WidgetEntryViewModel entry)
            {
                return entry;
            }
        }

        return null;
    }

    private void OnTabsPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is not { } entry
            || _dragTabs is not { } tabs
            || sender != tabs
            || !e.GetCurrentPoint(tabs).Properties.IsLeftButtonPressed
            || DataContext is not PanelViewModel viewModel)
        {
            return;
        }

        var position = e.GetPosition(tabs);
        if (!entry.IsDragging)
        {
            if (Math.Abs(position.X - _dragStart.X) < DragThreshold)
            {
                return;
            }

            e.Pointer.Capture(tabs);
            entry.IsDragging = true;
        }

        // The tab moves to the place of the one the pointer is over; the others make room right away.
        for (var index = 0; index < tabs.ItemCount; index++)
        {
            if (tabs.ContainerFromIndex(index) is { DataContext: WidgetEntryViewModel target } container
                && container.TranslatePoint(default, tabs) is { } left
                && position.X >= left.X && position.X < left.X + container.Bounds.Width)
            {
                viewModel.MoveWidget(entry, target);
                break;
            }
        }
    }

    private void OnTabsPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragCandidate is { IsDragging: true })
        {
            e.Handled = true;
            e.Pointer.Capture(null);
            EndTabDrag();
        }

        _dragCandidate = null;
        _dragTabs = null;
    }

    // Also reached when the drag is cut short, for example by switching to another window.
    private void EndTabDrag()
    {
        if (_dragCandidate is { IsDragging: true } entry)
        {
            entry.IsDragging = false;
            (DataContext as PanelViewModel)?.CommitOrder();
        }

        _dragCandidate = null;
        _dragTabs = null;
    }

    private void OnResizePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(ResizeThumb).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _resizing = true;
        _resizeStartCursor = ScreenPoint(e);
        _resizeStartSize = _panel.Size;
    }

    private void OnResizeMoved(object? sender, PointerEventArgs e)
    {
        if (!_resizing)
        {
            return;
        }

        // The corner being dragged moves with the window, so the drag is measured against the screen
        // instead of the window; that keeps the corner under the pointer.
        var cursor = ScreenPoint(e);
        var moved = new Vector((cursor.X - _resizeStartCursor.X) / RenderScaling, (cursor.Y - _resizeStartCursor.Y) / RenderScaling);
        var wider = _growth switch
        {
            PanelGrowth.Left => -moved.X,

            // Both sides follow the one that is dragged.
            PanelGrowth.BothSides => 2 * moved.X,
            _ => moved.X,
        };
        var higher = _growsUp ? -moved.Y : moved.Y;
        SizeRequested?.Invoke(this, new Size(Math.Max(0, _resizeStartSize.Width + wider), Math.Max(0, _resizeStartSize.Height + higher)));
    }

    private void OnResizeReleased(object? sender, PointerReleasedEventArgs e) => EndResize();

    private void EndResize()
    {
        if (_resizing)
        {
            _resizing = false;
            SizeCommitted?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnResizeReset(object? sender, TappedEventArgs e)
    {
        SizeRequested?.Invoke(this, null);
        SizeCommitted?.Invoke(this, EventArgs.Empty);
    }

    private PixelPoint ScreenPoint(PointerEventArgs e) => this.PointToScreen(e.GetPosition(this));
}

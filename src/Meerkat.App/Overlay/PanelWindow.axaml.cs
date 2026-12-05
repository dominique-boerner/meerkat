using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Meerkat.Abstractions;
using Meerkat.App.Animation;
using Meerkat.Platform;

namespace Meerkat.App.Overlay;

/// <summary>The side panel with the widget pages. Unlike the status bar it is a regular window that takes focus.</summary>
public partial class PanelWindow : Window
{
    private const double FallbackSlideDistance = 680;

    // How far the pointer has to move before a press on a tab becomes a drag.
    private const double DragThreshold = 4;

    private static readonly TimeSpan OpenDuration = TimeSpan.FromMilliseconds(240);
    private static readonly TimeSpan CloseDuration = TimeSpan.FromMilliseconds(170);

    private readonly IOverlayWindows _overlayWindows;
    private readonly ISystemAnimations _animations;
    private readonly TranslateTransform _slide = new();
    private readonly Tween _tween = new();

    // Identifies the most recent animation, so that a superseded one does not hide a panel that was reopened.
    private int _animationVersion;

    private bool _resizing;
    private int _resizeStartCursor;
    private double _resizeStartWidth;

    private WidgetEntryViewModel? _dragCandidate;
    private Point _dragStart;

    public PanelWindow(IOverlayWindows overlayWindows, ISystemAnimations animations)
    {
        _overlayWindows = overlayWindows;
        _animations = animations;
        InitializeComponent();
        PanelRoot.RenderTransform = _slide;

        // The buttons take the pointer events themselves, so the rail listens before they do.
        Rail.AddHandler(PointerPressedEvent, OnRailPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        Rail.AddHandler(PointerMovedEvent, OnRailPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        Rail.AddHandler(PointerReleasedEvent, OnRailPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        Rail.PointerCaptureLost += (_, _) => EndRailDrag();

        // The thumb marks the pointer events it handles, and its own drag events do not say where the pointer is.
        ResizeThumb.AddHandler(PointerPressedEvent, OnResizePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.AddHandler(PointerMovedEvent, OnResizeMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.AddHandler(PointerReleasedEvent, OnResizeReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.PointerCaptureLost += (_, _) => EndResize();
        ResizeThumb.DoubleTapped += OnResizeReset;
    }

    /// <summary>
    /// Raised when the user presses Escape. Losing the focus does not dismiss the panel: it is meant to stay
    /// next to the work it informs about.
    /// </summary>
    public event EventHandler? Dismissed;

    /// <summary>
    /// Raised while the user drags the panel's edge, with the requested width in device-independent units;
    /// null asks for the default width.
    /// </summary>
    public event EventHandler<double?>? WidthRequested;

    /// <summary>Raised when the user finished resizing, so the width can be saved.</summary>
    public event EventHandler? WidthCommitted;

    /// <summary>The values of <see cref="WidgetEntryViewModel.Badge"/> that show a badge, for the markup.</summary>
    public static WidgetSeverity WarningBadge => WidgetSeverity.Warning;

    public static WidgetSeverity ErrorBadge => WidgetSeverity.Error;

    private double SlideDistance => PanelRoot.Bounds.Width > 0 ? PanelRoot.Bounds.Width : FallbackSlideDistance;

    /// <summary>Positions the window using pixels of the screen.</summary>
    public void MoveToBounds(PixelRect bounds)
    {
        // The size is in units of the monitor the window is on, so the window goes there first.
        Position = bounds.Position;
        Width = ScreenGeometry.ExactUnits(bounds.Width, RenderScaling);
        Height = ScreenGeometry.ExactUnits(bounds.Height, RenderScaling);
        Position = bounds.Position;
    }

    /// <summary>Shows the panel, sliding it in from the screen edge.</summary>
    public void Open()
    {
        _animationVersion++;
        if (!IsVisible)
        {
            // Start off-screen; without this the panel would flash at its final position for one frame.
            _tween.Stop();
            _slide.X = SlideDistance;
            PanelRoot.Opacity = 0;
        }

        var position = Position;
        Show();

        // Keeps the panel out of the task switcher; it is reached through the hotkey and the tray instead.
        if (TryGetPlatformHandle()?.Handle is { } handle)
        {
            _overlayWindows.Configure(handle, OverlayWindowKind.Panel);
        }

        // The system may have placed the window itself when it appeared.
        Position = position;
        Activate();
        Animate(targetOffset: 0, targetOpacity: 1, OpenDuration, easeOut: true, onCompleted: null);
    }

    /// <summary>Slides the panel out and hides it afterwards.</summary>
    public void Dismiss(bool animated)
    {
        var version = ++_animationVersion;
        if (!animated)
        {
            _tween.Stop();
            Hide();
            return;
        }

        Animate(SlideDistance, targetOpacity: 0, CloseDuration, easeOut: false, onCompleted: () =>
        {
            if (version == _animationVersion)
            {
                Hide();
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

    // A tab is a button: a click selects the widget. Pressing and moving it drags it to a new place instead;
    // taking the pointer capture away from the button is what keeps the drag from ending in a click.
    private void OnRailPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Rail).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragCandidate = (e.Source as StyledElement)?.DataContext as WidgetEntryViewModel;
        _dragStart = e.GetPosition(Rail);
    }

    private void OnRailPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is not { } entry
            || !e.GetCurrentPoint(Rail).Properties.IsLeftButtonPressed
            || DataContext is not PanelViewModel viewModel)
        {
            return;
        }

        var position = e.GetPosition(Rail);
        if (!entry.IsDragging)
        {
            if (Math.Abs(position.Y - _dragStart.Y) < DragThreshold)
            {
                return;
            }

            e.Pointer.Capture(Rail);
            entry.IsDragging = true;
        }

        // The tab moves to the place of the one the pointer is over; the others make room right away.
        for (var index = 0; index < Rail.ItemCount; index++)
        {
            if (Rail.ContainerFromIndex(index) is { } container && container.TranslatePoint(default, Rail) is { } top
                && position.Y >= top.Y && position.Y < top.Y + container.Bounds.Height)
            {
                viewModel.MoveWidget(entry, index);
                break;
            }
        }
    }

    private void OnRailPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragCandidate is { IsDragging: true })
        {
            e.Handled = true;
            e.Pointer.Capture(null);
            EndRailDrag();
        }

        _dragCandidate = null;
    }

    // Also reached when the drag is cut short, for example by switching to another window.
    private void EndRailDrag()
    {
        if (_dragCandidate is { IsDragging: true } entry)
        {
            entry.IsDragging = false;
            (DataContext as PanelViewModel)?.CommitOrder();
        }

        _dragCandidate = null;
    }

    private void OnResizePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(ResizeThumb).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _resizing = true;
        _resizeStartCursor = ScreenX(e);
        _resizeStartWidth = Bounds.Width;
    }

    private void OnResizeMoved(object? sender, PointerEventArgs e)
    {
        // The edge being dragged moves with the window, so the drag is measured against the screen
        // instead of the window; that keeps the edge under the pointer.
        if (_resizing)
        {
            WidthRequested?.Invoke(this, _resizeStartWidth + ((_resizeStartCursor - ScreenX(e)) / RenderScaling));
        }
    }

    private void OnResizeReleased(object? sender, PointerReleasedEventArgs e) => EndResize();

    private void EndResize()
    {
        if (_resizing)
        {
            _resizing = false;
            WidthCommitted?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnResizeReset(object? sender, TappedEventArgs e)
    {
        WidthRequested?.Invoke(this, null);
        WidthCommitted?.Invoke(this, EventArgs.Empty);
    }

    private int ScreenX(PointerEventArgs e) => this.PointToScreen(e.GetPosition(this)).X;

    private void Animate(double targetOffset, double targetOpacity, TimeSpan duration, bool easeOut, Action? onCompleted)
    {
        // An animation that interrupts another continues from where that one was.
        var startOffset = _slide.X;
        var startOpacity = PanelRoot.Opacity;
        _tween.Start(
            // Without a duration the panel is where it belongs at once: for whoever turned animations off.
            _animations.AreEnabled ? duration : TimeSpan.Zero,
            progress =>
            {
                var eased = easeOut ? 1 - Math.Pow(1 - progress, 3) : Math.Pow(progress, 3);
                _slide.X = startOffset + ((targetOffset - startOffset) * eased);

                // The fade is shorter than the movement so the panel is readable while it is still arriving.
                PanelRoot.Opacity = startOpacity + ((targetOpacity - startOpacity) * Math.Min(1, progress / 0.6));
            },
            onCompleted);
    }
}

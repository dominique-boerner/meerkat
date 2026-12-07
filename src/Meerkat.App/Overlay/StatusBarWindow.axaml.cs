using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meerkat.App.Animation;
using Meerkat.Platform;

namespace Meerkat.App.Overlay;

/// <summary>
/// The status display, visible whenever the panel is not: the bar grows into the panel and comes back
/// when the panel shrinks. Its bar and cards can be clicked to open the panel, but the window never
/// becomes the active one, so the application the user works in keeps the keyboard focus.
/// </summary>
public partial class StatusBarWindow : Window
{
    // Gap between the bar and the cards, which each card brings along as its top margin.
    private const double CardGap = 6;

    // Wide enough for a title and a line of detail; cards with more text shorten it.
    private const double CardWidth = 390;

    private static readonly TimeSpan FlyOutDuration = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan MenuCheckInterval = TimeSpan.FromMilliseconds(350);

    private readonly IOverlayWindows _overlayWindows;
    private readonly DispatcherTimer _menuTimer;

    private double _positionX = StatusBarPlacement.DefaultX;
    private double _positionY = StatusBarPlacement.DefaultY;
    private PixelRect? _workingArea;
    private PixelRect? _anchor;
    private Size _barSize;

    private PixelPoint? _dragStartCursor;
    private Point _dragStartBar;
    private bool _hasMoved;

    private Control? _menuCardElement;
    private AlertCardViewModel? _menuCard;
    private int _menuIdleChecks;

    private StatusBarViewModel? _viewModel;
    private IReadOnlyList<PixelRectangle> _clickable = [];

    public StatusBarWindow(IOverlayWindows overlayWindows)
    {
        _overlayWindows = overlayWindows;
        InitializeComponent();

        // A dock is kept above other windows, out of the lists of windows and on every virtual desktop.
        X11Properties.SetNetWmWindowType(this, X11NetWmWindowType.Dock);

        Bar.SizeChanged += (_, _) => OnBarSizeChanged();
        Group.SizeChanged += (_, _) => ApplyPlacement();
        ScalingChanged += (_, _) => Dispatcher.UIThread.Post(ApplyPlacement);
        LayoutUpdated += (_, _) => UpdateClickableArea();

        Grip.PointerPressed += OnGripPressed;
        Grip.PointerMoved += OnGripMoved;
        Grip.PointerReleased += OnGripReleased;
        Grip.PointerCaptureLost += (_, _) => EndDrag();

        _menuTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = MenuCheckInterval };
        _menuTimer.Tick += (_, _) => CloseMenuWhenLeft();
    }

    /// <summary>Raised when the user has dragged the bar by its handle to a new place, with the position as fractions of the screen.</summary>
    public event EventHandler<(double X, double Y)>? BarMoved;

    /// <summary>Opacity of the bar and its cards; the menu is always opaque.</summary>
    public double BarOpacity
    {
        get => Group.Opacity;
        set => Group.Opacity = value;
    }

    /// <summary>
    /// The size of the bar alone, as it was laid out last; the panel grows out of a bar of this size.
    /// Empty before the bar was shown for the first time.
    /// </summary>
    public Size BarSize => _barSize;

    /// <summary>Where the window takes the pointer, in pixels from its top left corner; for tests.</summary>
    internal IReadOnlyList<PixelRectangle> ClickableArea => _clickable;

    /// <summary>The menu of a card, for what draws or tests the window.</summary>
    internal Avalonia.Controls.Primitives.Popup Menu => CardMenu;

    /// <summary>Places the bar; see <see cref="StatusBarPlacement"/> for the meaning of the two fractions.</summary>
    public void SetPosition(double x, double y)
    {
        _positionX = x;
        _positionY = y;
        ApplyPlacement();
    }

    /// <summary>
    /// Hangs the cards below a place on the screen, such as the icon of Meerkat in the menu bar of macOS,
    /// which then stands for the bar: the bar itself is not shown. Null gives the bar back.
    /// </summary>
    /// <param name="anchor">The place, in pixels of the screen.</param>
    public void SetAnchor(PixelRect? anchor)
    {
        _anchor = anchor;
        Bar.IsVisible = anchor is null;
        ApplyPlacement();
    }

    /// <summary>The part of the monitor the bar may use, in pixels of the screen.</summary>
    public void SetWorkingArea(PixelRect workingArea)
    {
        _workingArea = workingArea;
        ApplyPlacement();
    }

    /// <summary>Shows the window, telling the system again what kind of window it is.</summary>
    public void Reveal()
    {
        Configure();
        ApplyPlacement();
        Show();
        Configure();

        // The system may have placed the window itself when it appeared.
        Dispatcher.UIThread.Post(ApplyPlacement, DispatcherPriority.Background);
    }

    public void Conceal()
    {
        CloseMenu();
        Hide();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.Alerts.CollectionChanged -= OnCardsChanged;
            _viewModel.Cards.CollectionChanged -= OnCardsChanged;
        }

        _viewModel = DataContext as StatusBarViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.Alerts.CollectionChanged += OnCardsChanged;
            _viewModel.Cards.CollectionChanged += OnCardsChanged;
        }

        UpdateCardsVisibility();
    }

    protected override void OnClosed(EventArgs e)
    {
        _menuTimer.Stop();
        DataContext = null;
        base.OnClosed(e);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StatusBarViewModel.MoreHintsCount) or nameof(StatusBarViewModel.Notice))
        {
            UpdateCardsVisibility();
        }
    }

    private void OnCardsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateCardsVisibility();

    // Without cards their panel must take no width, or the window would reach beyond the bar.
    private void UpdateCardsVisibility() =>
        CardsPanel.IsVisible = _viewModel is { } viewModel
            && (viewModel.Alerts.Count > 0 || viewModel.Cards.Count > 0 || viewModel.MoreHintsCount is not null || viewModel.Notice is not null);

    private void OnBarSizeChanged()
    {
        if (Bar.Bounds.Width > 0)
        {
            _barSize = Bar.Bounds.Size;
        }

        // The bar takes the room its chips need, however many widgets report. The cards keep a fixed
        // width so that long texts are shortened, and only widen to stay flush with a longer bar.
        CardsPanel.Width = Math.Max(CardWidth, Bar.Bounds.Width);
        ApplyPlacement();
    }

    private void ApplyPlacement()
    {
        if (_anchor is { } anchor)
        {
            PlaceBelow(anchor);
            return;
        }

        var bar = Bar.Bounds.Size;
        if (_workingArea is not { } workingArea || bar.Width <= 0 || Group.Bounds.Width <= 0)
        {
            return;
        }

        var placement = StatusBarPlacement.Compute(_positionX, _positionY, ScreenGeometry.ToUnits(workingArea, DesktopScaling), bar);
        var horizontal = placement.GrowsLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Bar.HorizontalAlignment = horizontal;
        CardsPanel.HorizontalAlignment = horizontal;

        // Above the bar the gap belongs below the last card instead of above the first one.
        var dock = placement.GrowsUp ? Dock.Bottom : Dock.Top;
        DockPanel.SetDock(Bar, dock);
        DockPanel.SetDock(CardsPanel, dock);
        CardsPanel.Margin = placement.GrowsUp ? new Thickness(0, -CardGap, 0, CardGap) : default;

        var position = ScreenGeometry.PlaceStatusBar(_positionX, _positionY, workingArea, DesktopScaling, Group.Bounds.Size, bar);
        if (Position != position)
        {
            Position = position;
        }
    }

    // The cards hang from the top of the working area, flush with the side of the anchor that is nearer to
    // the edge of the screen, as the panel is that opens there.
    private void PlaceBelow(PixelRect anchor)
    {
        if (_workingArea is not { } area || Group.Bounds.Width <= 0)
        {
            return;
        }

        CardsPanel.HorizontalAlignment = HorizontalAlignment.Left;
        DockPanel.SetDock(CardsPanel, Dock.Top);
        CardsPanel.Margin = default;

        var scaling = DesktopScaling;
        var width = (int)Math.Round(Group.Bounds.Width * scaling);
        var edge = (int)Math.Round(StatusBarPlacement.HorizontalEdge * scaling);
        var isRight = anchor.X + (anchor.Width / 2) > area.X + (area.Width / 2);
        var left = Math.Max(area.X + edge, Math.Min(isRight ? anchor.Right - width : anchor.X, area.Right - edge - width));
        var position = new PixelPoint(left, area.Y);
        if (Position != position)
        {
            Position = position;
        }
    }

    // Beside a short bar and between the cards the window is empty; clicks there belong to what lies below.
    private void UpdateClickableArea()
    {
        var scaling = RenderScaling;
        var rectangles = this.GetVisualDescendants()
            .OfType<Control>()
            .Where(control => control.Classes.Contains("hit") && control.IsEffectivelyVisible)
            .Select(control => control.TranslatePoint(default, this) is { } topLeft
                ? ToPixels(new Rect(topLeft, control.Bounds.Size), scaling)
                : default)
            .Where(rectangle => rectangle.Width > 0 && rectangle.Height > 0)
            .ToList();
        if (rectangles.Count > 0 && !rectangles.SequenceEqual(_clickable))
        {
            _clickable = rectangles;
            if (Handle is { } handle)
            {
                _overlayWindows.SetClickableArea(handle, rectangles);
            }
        }
    }

    private void OnDismissClick(object? sender, RoutedEventArgs e)
    {
        // The button lies in the card it puts away.
        if ((sender as Control)?.Parent is Control card)
        {
            FlyOut(card, viewModel => viewModel.DismissAlertCommand);
        }
    }

    /// <summary>Lets a card leave to the right and puts it away once it is gone.</summary>
    private void FlyOut(Control card, Func<StatusBarViewModel, System.Windows.Input.ICommand> command)
    {
        if (card.DataContext is not AlertCardViewModel alert || DataContext is not StatusBarViewModel viewModel)
        {
            return;
        }

        // Out of reach while it leaves, so that a second click cannot put it away twice.
        card.IsHitTestVisible = false;
        var transform = new TranslateTransform();
        card.RenderTransform = transform;
        var distance = card.Bounds.Width + 40;
        new Tween().Start(
            FlyOutDuration,
            progress =>
            {
                transform.X = distance * progress * progress;
                card.Opacity = 1 - progress;
            },
            () => command(viewModel).Execute(alert));
    }

    private void OnCardPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right || sender is not Control { DataContext: AlertCardViewModel card } element)
        {
            return;
        }

        e.Handled = true;
        OpenMenu(element, card);
    }

    internal void OpenMenu(Control element, AlertCardViewModel card)
    {
        CardMenu.IsOpen = false;
        _menuCard = card;
        _menuCardElement = element;
        _menuIdleChecks = 0;

        CardMenu.PlacementTarget = element;
        CardMenu.IsOpen = true;
        _menuTimer.Start();
    }

    private void OnCardMenuClick(object? sender, RoutedEventArgs e)
    {
        var card = _menuCard;
        var element = _menuCardElement;
        CloseMenu();
        if (card is null || element is null || DataContext is not StatusBarViewModel viewModel)
        {
            return;
        }

        switch ((sender as Control)?.Tag)
        {
            case "Dismiss":
                FlyOut(element, shown => shown.DismissAlertCommand);
                break;
            case "Hour":
                FlyOut(element, shown => shown.MuteAlertForAnHourCommand);
                break;
            case "Tomorrow":
                FlyOut(element, shown => shown.MuteAlertUntilTomorrowCommand);
                break;
            default:
                viewModel.OpenAlertCommand.Execute(card);
                break;
        }
    }

    /// <summary>
    /// A menu normally closes when the user clicks elsewhere. This window never becomes the active one, so
    /// it does not hear of clicks elsewhere; the menu closes once the pointer has left it and the cards instead.
    /// </summary>
    private void CloseMenuWhenLeft()
    {
        if (CardMenuContent.IsPointerOver || CardsPanel.IsPointerOver)
        {
            _menuIdleChecks = 0;
        }
        else if (++_menuIdleChecks >= 2)
        {
            CloseMenu();
        }
    }

    private void CloseMenu()
    {
        _menuTimer.Stop();
        _menuCard = null;
        _menuCardElement = null;
        CardMenu.IsOpen = false;
    }

    // Marking the press as handled keeps it from the bar, which would otherwise take it as the start of a click.
    private void OnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Grip).Properties.IsLeftButtonPressed || _workingArea is not { } workingArea)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(Grip);
        _dragStartCursor = GetCursor(e);
        _dragStartBar = ScreenGeometry.BarTopLeft(_positionX, _positionY, ScreenGeometry.ToUnits(workingArea, DesktopScaling), Bar.Bounds.Size);
        _hasMoved = false;
    }

    private void OnGripMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStartCursor is not { } start || _workingArea is not { } workingArea)
        {
            return;
        }

        var cursor = GetCursor(e);
        var offset = new Point((cursor.X - start.X) / DesktopScaling, (cursor.Y - start.Y) / DesktopScaling);
        if (offset == default && !_hasMoved)
        {
            return;
        }

        _hasMoved = true;
        (_positionX, _positionY) = StatusBarPlacement.FromBarPosition(
            _dragStartBar + offset,
            ScreenGeometry.ToUnits(workingArea, DesktopScaling),
            Bar.Bounds.Size);
        ApplyPlacement();
    }

    private void OnGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragStartCursor is null)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(null);
        EndDrag();
    }

    private void EndDrag()
    {
        if (_dragStartCursor is null)
        {
            return;
        }

        _dragStartCursor = null;
        if (_hasMoved)
        {
            BarMoved?.Invoke(this, (_positionX, _positionY));
        }
    }

    // The window moves under the pointer while it is dragged, so only the position on the screen says how far it went.
    private PixelPoint GetCursor(PointerEventArgs e) => this.PointToScreen(e.GetPosition(this));

    // The handle the system knows the window by; a window that was closed has none.
    private nint? Handle => TryGetPlatformHandle()?.Handle;

    private void Configure()
    {
        if (Handle is { } handle)
        {
            _overlayWindows.Configure(handle, OverlayWindowKind.StatusBar);
        }
    }

    private static PixelRectangle ToPixels(Rect rectangle, double scaling)
    {
        var pixels = PixelRect.FromRect(rectangle, scaling);
        return new PixelRectangle(pixels.X, pixels.Y, pixels.Width, pixels.Height);
    }
}

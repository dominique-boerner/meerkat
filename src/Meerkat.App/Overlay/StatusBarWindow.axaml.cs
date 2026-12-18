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

    // Long enough that a pointer passing over the bar does not unfold it, and that one leaving it by a hair does not fold it.
    private static readonly TimeSpan UnfoldDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan FoldDelay = TimeSpan.FromMilliseconds(400);

    private readonly IOverlayWindows _overlayWindows;
    private readonly DispatcherTimer _menuTimer;
    private readonly DispatcherTimer _unfoldTimer;
    private readonly DispatcherTimer _foldTimer;
    private bool _isPointerOnBar;

    private double _positionX = StatusBarPlacement.DefaultX;
    private double _positionY = StatusBarPlacement.DefaultY;
    private EdgeGap _gap = EdgeGap.Standard;
    private PixelRect? _workingArea;
    private Size _barSize;

    private PixelPoint? _dragStartCursor;
    private Point _dragGrab;
    private bool _hasMoved;
    private Border? _pressedButton;

    private Control? _menuCardElement;
    private AlertCardViewModel? _menuCard;
    private int _menuIdleChecks;

    private StatusBarViewModel? _viewModel;
    private IReadOnlyList<PixelRectangle> _clickable = [];

    /// <param name="animations">Says whether the user wants things to move; without it the chips of the bar change at once.</param>
    public StatusBarWindow(IOverlayWindows overlayWindows, ISystemAnimations? animations = null)
    {
        _overlayWindows = overlayWindows;
        InitializeComponent();

        ApplyWindowType();

        Bar.SizeChanged += (_, _) => OnBarSizeChanged();
        Group.SizeChanged += (_, _) => ApplyPlacement();
        ScalingChanged += (_, _) => Dispatcher.UIThread.Post(ApplyPlacement);
        LayoutUpdated += (_, _) => UpdateClickableArea();

        Grip.PointerPressed += OnGripPressed;
        Grip.PointerMoved += OnGripMoved;
        Grip.PointerReleased += OnGripReleased;
        Grip.PointerCaptureLost += (_, _) => EndDrag();

        foreach (var button in new[] { Gear, Pin })
        {
            button.PointerPressed += OnBarButtonPressed;
            button.PointerReleased += OnBarButtonReleased;
            button.PointerCaptureLost += (_, _) => _pressedButton = null;
        }

        Collapsing.SetMoves(this, animations is null ? null : () => animations.AreEnabled);
        Bar.PointerEntered += (_, _) => OnPointerOnBar(true);
        Bar.PointerExited += (_, _) => OnPointerOnBar(false);
        _unfoldTimer = new DispatcherTimer { Interval = UnfoldDelay };
        _unfoldTimer.Tick += (_, _) => Unfold(true);
        _foldTimer = new DispatcherTimer { Interval = FoldDelay };
        _foldTimer.Tick += (_, _) => Unfold(false);

        _menuTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = MenuCheckInterval };
        _menuTimer.Tick += (_, _) => CloseMenuWhenLeft();
    }

    /// <summary>Raised when the user has dragged the bar by its handle to a new place, with the position as fractions of the screen.</summary>
    public event EventHandler<(double X, double Y)>? BarMoved;

    /// <summary>
    /// The working area of the monitor a point of the screen lies on, in pixels; null where no monitor
    /// is. With it the bar can be dragged onto another monitor; without it, it stays on its own.
    /// </summary>
    public Func<PixelPoint, PixelRect?>? WorkingAreaAt { get; set; }

    /// <summary>The part of the monitor the bar is on, which another one may be after it was dragged.</summary>
    public PixelRect? WorkingArea => _workingArea;

    /// <summary>Opacity of the bar and its cards; the menu is always opaque.</summary>
    public double BarOpacity
    {
        get => Group.Opacity;
        set => Group.Opacity = value;
    }

    /// <summary>
    /// The size of the bar alone at its longest, as it was laid out last; the panel grows out of a bar of this size.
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

    /// <summary>What the bar and its cards keep free at the edges of the screen.</summary>
    public void SetGap(EdgeGap gap)
    {
        _gap = gap;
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
        // A bar that comes back is folded, wherever the pointer was when it went.
        _isPointerOnBar = false;
        Bar.Classes.Set("over", false);
        Unfold(false);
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
        _unfoldTimer.Stop();
        _foldTimer.Stop();
        DataContext = null;
        base.OnClosed(e);
    }

    /// <summary>
    /// The pointer came onto the bar or left it. The handle shows at once; the sources that are fine
    /// follow after a moment and go a little later, and not at all while the bar is being moved.
    /// </summary>
    internal void OnPointerOnBar(bool isOn)
    {
        _isPointerOnBar = isOn;
        _unfoldTimer.Stop();
        _foldTimer.Stop();
        if (_dragStartCursor is not null)
        {
            return;
        }

        Bar.Classes.Set("over", isOn);
        (isOn ? _unfoldTimer : _foldTimer).Start();
    }

    /// <summary>Shows every source, or only those that are not fine. The window is not activated by it.</summary>
    internal void Unfold(bool unfolded)
    {
        _unfoldTimer.Stop();
        _foldTimer.Stop();
        if (_viewModel is { } viewModel && (!unfolded || (_isPointerOnBar && _dragStartCursor is null)))
        {
            viewModel.IsUnfolded = unfolded;
        }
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
            _barSize = SlotSize();
        }

        // The window is as wide as the bar gets, so that it neither moves nor changes its size while the
        // bar folds and unfolds; doing that with every frame is what makes such a movement stutter.
        if (Group.MinWidth != _barSize.Width)
        {
            Group.MinWidth = _barSize.Width;
        }

        // The bar takes the room its chips need, however many widgets report. The cards keep a fixed
        // width so that long texts are shortened, and only widen to stay flush with a longer bar.
        CardsPanel.Width = Math.Max(CardWidth, _barSize.Width);
        ApplyPlacement();
    }

    /// <summary>
    /// The room the bar takes at its longest, folded or unfolded. The bar is placed as if it always had
    /// that length and lies at the end of the room that faces the edge of the screen, so its end there
    /// stays where the user put it while the other end comes and goes.
    /// </summary>
    private Size SlotSize()
    {
        var chips = SourceChips.GetVisualDescendants().OfType<Collapsing>().ToList();
        var now = chips.Sum(chip => chip.Bounds.Width) + FineSources.Bounds.Width;
        var unfolded = chips.Sum(chip => chip.FullWidth);
        var folded = chips.Where(chip => chip.IsShown).Sum(chip => chip.FullWidth) + (FineSources.IsShown ? FineSources.FullWidth : 0);
        var longest = Bar.Bounds.Width - now + Math.Max(unfolded, folded);

        // Whole units, so that a chip on its way does not move the room by a fraction.
        return new Size(Math.Ceiling(Math.Max(Bar.Bounds.Width, longest)), Bar.Bounds.Height);
    }

    private void ApplyPlacement()
    {
        var bar = _barSize;
        if (_workingArea is not { } workingArea || bar.Width <= 0 || Group.Bounds.Width <= 0)
        {
            return;
        }

        var placement = StatusBarPlacement.Compute(_positionX, _positionY, ScreenGeometry.ToUnits(workingArea, DesktopScaling), bar, _gap);
        var horizontal = placement.GrowsLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Bar.HorizontalAlignment = horizontal;
        CardsPanel.HorizontalAlignment = horizontal;

        // Above the bar the gap belongs below the last card instead of above the first one.
        var dock = placement.GrowsUp ? Dock.Bottom : Dock.Top;
        DockPanel.SetDock(Bar, dock);
        DockPanel.SetDock(CardsPanel, dock);
        CardsPanel.Margin = placement.GrowsUp ? new Thickness(0, -CardGap, 0, CardGap) : default;

        var position = ScreenGeometry.PlaceStatusBar(_positionX, _positionY, workingArea, DesktopScaling, Group.Bounds.Size, bar, _gap);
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
            .Select(control => ClickableRectangle(control) is { } rectangle ? ToPixels(rectangle, scaling) : default)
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

    // While a chip is on its way the bar counts as long as it gets: what the window shows and where it
    // takes clicks is set once for the movement and once after it, not anew with every frame.
    private Rect? ClickableRectangle(Control control)
    {
        if (control.TranslatePoint(default, this) is not { } topLeft)
        {
            return null;
        }

        var size = control.Bounds.Size;
        if (control != Bar || !IsFolding || _barSize.Width <= size.Width)
        {
            return new Rect(topLeft, size);
        }

        var left = Bar.HorizontalAlignment == HorizontalAlignment.Right ? topLeft.X + size.Width - _barSize.Width : topLeft.X;
        return new Rect(left, topLeft.Y, _barSize.Width, size.Height);
    }

    private bool IsFolding => FineSources.IsMoving || SourceChips.GetVisualDescendants().OfType<Collapsing>().Any(chip => chip.IsMoving);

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

    // The press is kept from the bar, as that on the grip is: a click on the gear opens the settings and
    // one on the pin changes whether Meerkat stays in front, and neither opens the panel.
    private void OnBarButtonPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border button || !e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(button);
        _unfoldTimer.Stop();
        _pressedButton = button;
    }

    // A click is a press that is let go of where it began; one that was dragged off it is taken back.
    private void OnBarButtonReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressedButton is not { } button || button != sender)
        {
            return;
        }

        _pressedButton = null;
        e.Handled = true;
        e.Pointer.Capture(null);
        if (!new Rect(button.Bounds.Size).Contains(e.GetPosition(button)) || DataContext is not StatusBarViewModel bar)
        {
            return;
        }

        if (button == Gear)
        {
            bar.OpenSettingsCommand.Execute(null);
        }
        else
        {
            bar.TogglePinCommand.Execute(null);
        }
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
        _unfoldTimer.Stop();
        _dragStartCursor = GetCursor(e);

        // Where in the bar the pointer took it, in units: that is what stays the same on a monitor that
        // is scaled differently, where the bar has another size in pixels.
        var bar = ScreenGeometry.BarTopLeft(_positionX, _positionY, ScreenGeometry.ToUnits(workingArea, DesktopScaling), _barSize, _gap);
        _dragGrab = InArea(_dragStartCursor.Value, workingArea) - bar;
        _hasMoved = false;
    }

    private void OnGripMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStartCursor is not { } start || _workingArea is not { } workingArea)
        {
            return;
        }

        var cursor = GetCursor(e);
        if (cursor == start && !_hasMoved)
        {
            return;
        }

        _hasMoved = true;

        // Over the edge of its monitor the bar goes on to the one the pointer is on, and stays under
        // the pointer as it crosses, because it is placed by where the pointer took it.
        if (WorkingAreaAt?.Invoke(cursor) is { } entered && entered != workingArea)
        {
            _workingArea = workingArea = entered;
        }

        (_positionX, _positionY) = StatusBarPlacement.FromBarPosition(
            InArea(cursor, workingArea) - _dragGrab,
            ScreenGeometry.ToUnits(workingArea, DesktopScaling),
            _barSize,
            _gap);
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

        // What was held back while the bar moved.
        OnPointerOnBar(_isPointerOnBar);
        if (_hasMoved)
        {
            BarMoved?.Invoke(this, (_positionX, _positionY));
        }
    }

    // The window moves under the pointer while it is dragged, so only the position on the screen says how far it went.
    private PixelPoint GetCursor(PointerEventArgs e) => this.PointToScreen(e.GetPosition(this));

    // A point of the screen in units from the corner of a working area, as the bar is placed.
    private Point InArea(PixelPoint point, PixelRect workingArea) =>
        new((point.X - workingArea.X) / DesktopScaling, (point.Y - workingArea.Y) / DesktopScaling);

    // The handle the system knows the window by; a window that was closed has none.
    private nint? Handle => TryGetPlatformHandle()?.Handle;

    // The pin was put in or taken out: the system is told, as it is when the window is shown.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TopmostProperty)
        {
            return;
        }

        ApplyWindowType();
        if (!IsVisible || !OperatingSystem.IsLinux())
        {
            Configure();
            return;
        }

        // Under X11 the window manager reads the type of a window when the window appears, and not
        // again: the bar is taken away and shown anew. The window manager also clears what it was asked
        // for a window once that is gone, some time after, so it is asked once more when that is over.
        Hide();
        Reveal();
        DispatcherTimer.RunOnce(Configure, RemapDelay);
    }

    private static readonly TimeSpan RemapDelay = TimeSpan.FromMilliseconds(150);

    // A dock is kept above other windows, out of the lists of windows and on every virtual desktop,
    // whatever else is asked for it. A bar that may be covered is therefore a window like any other;
    // the lists and the desktops are then seen to by what the platform asks for.
    private void ApplyWindowType() =>
        X11Properties.SetNetWmWindowType(this, Topmost ? X11NetWmWindowType.Dock : X11NetWmWindowType.Normal);

    private void Configure()
    {
        if (Handle is { } handle)
        {
            _overlayWindows.Configure(handle, OverlayWindowKind.StatusBar, Topmost);
        }
    }

    private static PixelRectangle ToPixels(Rect rectangle, double scaling)
    {
        var pixels = PixelRect.FromRect(rectangle, scaling);
        return new PixelRectangle(pixels.X, pixels.Y, pixels.Width, pixels.Height);
    }
}

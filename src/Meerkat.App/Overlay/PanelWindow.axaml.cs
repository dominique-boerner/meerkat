using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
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
    // How far the pointer has to move before a press on a tab becomes a drag: sideways, or up and down
    // towards another row, which takes more so that a click does not turn into a drag.
    private const double DragThreshold = 4;
    private const double RowDragThreshold = 12;

    // The line around the panel, which the bar does not have.
    private const double Edge = 1;

    // The panel is pulled open and shut as by a spring, so a change of mind on the way is followed from
    // where the panel is and as fast as it was going. Opening swings a little beyond the size and back;
    // see PanelPlacement.Overshoot for the room this needs. Closing is faster and does not swing: what
    // goes away should not ask for attention.
    private const double OpenStiffness = 380;
    private const double OpenDamping = 0.75;
    private const double CloseStiffness = 900;

    // What the bar does not show comes in piece by piece, each once the panel has grown far enough for
    // it and each with a small movement of its own: first the buttons and the tabs, one after the
    // other, then the page.
    private const double PartStiffness = 420;
    private const double PartDamping = 0.8;
    private const double ButtonsFrom = 0.3;
    private const double TabsFrom = 0.3;
    private const double TabsApart = 0.07;
    private const double TabsUntil = 0.6;
    private const double PageHeadFrom = 0.6;
    private const double PageFrom = 0.72;
    private const double HeadShift = 8;
    private const double PageShift = 12;

    // The animal gets up with more of a swing than the panel has.
    private const double PoseStiffness = 300;
    private const double PoseDamping = 0.55;

    // The mark of the selected tab travels to another tab with its front edge ahead and its back edge
    // behind, so it stretches on the way and gathers itself where it arrives.
    private const double FrontStiffness = 700;
    private const double BackStiffness = 300;
    private const double EdgeDamping = 0.85;
    private const double EdgeRestDistance = 0.25;
    private const double EdgeRestSpeed = 5;

    // What a tab keeps free on either side; the mark is as wide as the chip, not as the tab.
    private const double TabGap = 2;

    // The panel is as opaque as the bar at first and fully opaque once it has grown this far.
    private const double OpaqueFrom = 0.3;

    // The bar is not quite opaque even at full opacity; see Overlay.Surface.
    private const double BarSurfaceOpacity = 0.95;

    private readonly IOverlayWindows _overlayWindows;
    private readonly ISystemAnimations _animations;

    // From 0, the bar, to 1, the open panel; a little beyond while it swings.
    private readonly Spring _growth = new();
    private readonly Spring _pose = new();
    private readonly Part _buttons = new(ButtonsFrom);
    private readonly Part _pageHead = new(PageHeadFrom);
    private readonly Part _page = new(PageFrom);
    private readonly List<Part> _tabs = [];

    // The left and the right edge of the mark of the selected tab and its top, in units from the top left
    // corner of the head.
    private readonly Spring _markLeft = new();
    private readonly Spring _markRight = new();
    private readonly Spring _markTop = new();
    private WidgetEntryViewModel? _marked;
    private Rect _markTarget;
    private bool _markTravelsRight;
    private bool _isMarkMoving;
    private TimeSpan? _lastMarkFrame;
    private PanelViewModel? _viewModel;

    // 1 while the panel is to be open, 0 while it is to be the bar.
    private double _target;
    private bool _isMoving;
    private TimeSpan? _lastFrame;

    // Where the panel starts and where it ends, in units from the top left corner of the window.
    private Rect _bar = new(0, 0, 200, 30);
    private Rect _panel = new(0, 0, 680, 640);
    private PanelGrowth _side = PanelGrowth.Left;
    private bool _growsUp;
    private bool _isSettled;

    private bool _resizing;
    private PixelPoint _resizeStartCursor;
    private Size _resizeStartSize;

    private PixelPoint? _moveStartCursor;
    private bool _hasMoved;

    private WidgetEntryViewModel? _dragCandidate;
    private Point _dragStart;

    public PanelWindow(IOverlayWindows overlayWindows, ISystemAnimations animations)
    {
        _overlayWindows = overlayWindows;
        _animations = animations;
        InitializeComponent();
        NextPicture = RequestAnimationFrame;

        // One list holds tabs of two kinds and the line between them, each with a look of its own.
        Tabs.ItemTemplate = new FuncDataTemplate<object>((item, _) => TemplateOf(item).Build(item), supportsRecycling: false);

        // The buttons take the pointer events themselves, so the tabs listen before they do.
        Tabs.AddHandler(PointerPressedEvent, OnTabsPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        Tabs.AddHandler(PointerMovedEvent, OnTabsPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        Tabs.AddHandler(PointerReleasedEvent, OnTabsPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        Tabs.PointerCaptureLost += (_, _) => EndTabDrag();

        // The thumb marks the pointer events it handles, and its own drag events do not say where the pointer is.
        ResizeThumb.AddHandler(PointerPressedEvent, OnResizePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.AddHandler(PointerMovedEvent, OnResizeMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.AddHandler(PointerReleasedEvent, OnResizeReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        ResizeThumb.PointerCaptureLost += (_, _) => EndResize();
        ResizeThumb.DoubleTapped += OnResizeReset;

        Grip.PointerPressed += OnGripPressed;
        Grip.PointerMoved += OnGripMoved;
        Grip.PointerReleased += OnGripReleased;
        Grip.PointerCaptureLost += (_, _) => EndMove();

        // The head is measured only once the window is shown; the page takes what the head leaves.
        Header.SizeChanged += (_, _) => Apply();

        // The first row of tabs ends before the buttons.
        HeaderButtons.SizeChanged += (_, _) => Apply();

        // A tab may move or change its width at any time, and the mark stays with it.
        LayoutUpdated += (_, _) => PlaceMark();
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

    /// <summary>Raised when the user takes the handle in the head, with where the pointer is on the screen.</summary>
    public event EventHandler<PixelPoint>? MoveStarted;

    /// <summary>Raised while the handle is dragged, with where the pointer is on the screen now.</summary>
    public event EventHandler<PixelPoint>? MoveRequested;

    /// <summary>Raised when the user let go of the handle after dragging it, so the place can be saved.</summary>
    public event EventHandler? MoveCommitted;

    /// <summary>
    /// Whether the panel can be dragged to another place. One that hangs below the icon in the menu bar
    /// cannot: it is where the icon is. It has no handle then.
    /// </summary>
    public bool CanBeMoved
    {
        get => Grip.IsVisible;
        set => Grip.IsVisible = value;
    }

    /// <summary>The values of <see cref="WidgetEntryViewModel.Badge"/> that show a badge, for the markup.</summary>
    public static WidgetSeverity WarningBadge => WidgetSeverity.Warning;

    public static WidgetSeverity ErrorBadge => WidgetSeverity.Error;

    /// <summary>The opacity of the status bar. The panel starts with it and is opaque once it has grown.</summary>
    public double BarOpacity { get; set; } = 1;

    /// <summary>From 0, as large as the status bar, to 1, open; for tests.</summary>
    internal double Progress => _growth.Position;

    /// <summary>
    /// Asks to be called once with the time of the next picture the screen shows. Tests put a clock of
    /// their own here, so that a movement takes the steps they say and not those the machine has time for.
    /// </summary>
    internal Action<Action<TimeSpan>> NextPicture { get; set; }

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
        Width = ScreenGeometry.ExactUnits(window.Width, DesktopScaling);
        Height = ScreenGeometry.ExactUnits(window.Height, DesktopScaling);
        Position = window.Position;

        _bar = placement.Bar.Translate(-(Vector)placement.Window.TopLeft);
        _panel = placement.Panel.Translate(-(Vector)placement.Window.TopLeft);
        _side = placement.Growth;
        _growsUp = placement.GrowsUp;

        // The head lies at the edge the bar is at, and the corner to drag at the one that faces the screen.
        DockPanel.SetDock(Header, _growsUp ? Dock.Bottom : Dock.Top);
        ResizeThumb.HorizontalAlignment = _side == PanelGrowth.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ResizeThumb.VerticalAlignment = _growsUp ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        ResizeThumb.Cursor = new Cursor(
            placement.FullHeight ? StandardCursorType.SizeWestEast
            : (_side == PanelGrowth.Left) == _growsUp ? StandardCursorType.TopLeftCorner
            : StandardCursorType.TopRightCorner);
        ResizeThumb.IsVisible = !placement.FillsArea;

        Apply();
        if (_isSettled)
        {
            LimitClicksToThePanel();
        }
    }

    /// <summary>Shows the panel, growing it out of the status bar.</summary>
    public void Open()
    {
        _target = 1;
        if (!IsVisible)
        {
            // Start as the bar; without this the panel would flash at its full size for one frame.
            Rest(0);
            Apply();
        }

        // While it moves, the panel is drawn anywhere in the window.
        Settle(false);
        var position = Position;
        Show();

        // Keeps the panel out of the task switcher; it is reached through the hotkey and the tray instead.
        if (Handle is { } handle)
        {
            _overlayWindows.Configure(handle, OverlayWindowKind.Panel, Topmost);
        }

        // The system may have placed the window itself when it appeared.
        Position = position;
        Activate();
        Move();
    }

    /// <summary>Shrinks the panel back into the status bar and hides it afterwards.</summary>
    public void Dismiss(bool animated)
    {
        _target = 0;
        Settle(false);
        if (animated && IsVisible)
        {
            Move();
        }
        else
        {
            Collapse();
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }

        _viewModel = DataContext as PanelViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        DataContext = null;
        base.OnClosed(e);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PanelViewModel.SelectedWidget))
        {
            PlaceMark();
        }
    }

    /// <summary>
    /// Puts the mark at the selected tab. It travels there when the user chose another tab in an open
    /// panel; whatever else changes where the tab is, the mark is there with it at once.
    /// </summary>
    private void PlaceMark()
    {
        var selected = _viewModel?.SelectedWidget;
        if (selected is null
            || FindTab(selected) is not { Bounds.Width: > 0 } tab
            || tab.TranslatePoint(default, Header) is not { } origin)
        {
            Selection.IsVisible = false;
            _marked = null;
            _isMarkMoving = false;
            return;
        }

        var target = new Rect(origin.X + TabGap, origin.Y, Math.Max(0, tab.Bounds.Width - (2 * TabGap)), tab.Bounds.Height);
        var chosen = selected != _marked;
        if (chosen && _marked is not null && _isSettled && _animations.AreEnabled)
        {
            _markTravelsRight = target.Center.X > (_markLeft.Position + _markRight.Position) / 2;
            if (!_isMarkMoving)
            {
                _isMarkMoving = true;
                _lastMarkFrame = null;
                NextPicture(OnMarkFrame);
            }
        }
        else if (chosen || !_isMarkMoving || !_isSettled)
        {
            _isMarkMoving = false;
            _markLeft.SnapTo(target.X);
            _markRight.SnapTo(target.Right);
            _markTop.SnapTo(target.Y);
        }

        _marked = selected;
        _markTarget = target;

        // A tab that is still coming in brings its mark along, and the bar the panel starts as has none.
        var grown = Math.Clamp(_growth.Position / OpaqueFrom, 0, 1);
        Selection.Opacity = grown * tab.Opacity;
        Selection.IsVisible = true;
        ShowMark();
    }

    private void OnMarkFrame(TimeSpan time)
    {
        if (!_isMarkMoving)
        {
            return;
        }

        var seconds = _lastMarkFrame is { } last ? Math.Max(0, (time - last).TotalSeconds) : 0;
        _lastMarkFrame = time;
        _markLeft.Advance(_markTarget.X, _markTravelsRight ? BackStiffness : FrontStiffness, EdgeDamping, seconds);
        _markRight.Advance(_markTarget.Right, _markTravelsRight ? FrontStiffness : BackStiffness, EdgeDamping, seconds);
        _markTop.Advance(_markTarget.Y, FrontStiffness, EdgeDamping, seconds);
        if (_markLeft.IsAtRest(_markTarget.X, EdgeRestDistance, EdgeRestSpeed)
            && _markRight.IsAtRest(_markTarget.Right, EdgeRestDistance, EdgeRestSpeed)
            && _markTop.IsAtRest(_markTarget.Y, EdgeRestDistance, EdgeRestSpeed))
        {
            _isMarkMoving = false;
            _markLeft.SnapTo(_markTarget.X);
            _markRight.SnapTo(_markTarget.Right);
            _markTop.SnapTo(_markTarget.Y);
        }
        else
        {
            NextPicture(OnMarkFrame);
        }

        ShowMark();
    }

    private void ShowMark()
    {
        Canvas.SetLeft(Selection, _markLeft.Position);
        Canvas.SetTop(Selection, _markTop.Position);
        Selection.Width = Math.Max(0, _markRight.Position - _markLeft.Position);
        Selection.Height = _markTarget.Height;
    }

    private Control? FindTab(WidgetEntryViewModel widget) => Tabs.ContainerFromItem(widget);

    private TabRowsPanel? Rows => Tabs.ItemsPanelRoot as TabRowsPanel;

    private IDataTemplate TemplateOf(object item) => (IDataTemplate)Resources[item switch
    {
        TabSeparator => "SeparatorTab",
        WidgetEntryViewModel { HasStatus: true } => "StatusTab",
        _ => "PlainTab",
    }]!;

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
        _isMoving = false;
        Rest(0);
        Apply();

        // The bar is back before the panel is gone, so that there is no moment without either.
        Collapsed?.Invoke(this, EventArgs.Empty);
        Hide();
    }

    /// <summary>Lets the panel go where it is to be, from where it is and as fast as it is going.</summary>
    private void Move()
    {
        // Without movement the panel is where it belongs at once: for whoever turned animations off.
        if (!_animations.AreEnabled)
        {
            _isMoving = false;
            if (_target > 0)
            {
                Rest(1);
                Apply();
                Settle(true);
            }
            else
            {
                Collapse();
            }

            return;
        }

        if (!_isMoving)
        {
            _isMoving = true;
            _lastFrame = null;
            NextPicture(OnFrame);
        }
    }

    // Called once for every picture the screen shows, which is what keeps the movement even.
    private void OnFrame(TimeSpan time)
    {
        if (!_isMoving)
        {
            return;
        }

        var seconds = _lastFrame is { } last ? Math.Max(0, (time - last).TotalSeconds) : 0;
        _lastFrame = time;
        var opening = _target > 0;
        _growth.Advance(_target, opening ? OpenStiffness : CloseStiffness, opening ? OpenDamping : 1, seconds);
        _pose.Advance(_target, opening ? PoseStiffness : CloseStiffness, opening ? PoseDamping : 1, seconds);
        var atRest = _growth.IsAtRest(_target) && _pose.IsAtRest(_target);
        foreach (var part in Parts())
        {
            var shown = part.Target(_growth.Position);
            part.Spring.Advance(shown, opening ? PartStiffness : CloseStiffness, opening ? PartDamping : 1, seconds);
            atRest &= part.Spring.IsAtRest(shown);
        }

        Apply();
        if (!opening && _growth.IsAtRest(0))
        {
            Collapse();
            return;
        }

        if (opening && !_isSettled && _growth.IsAtRest(1))
        {
            Settle(true);
        }

        if (atRest)
        {
            _isMoving = false;
            return;
        }

        NextPicture(OnFrame);
    }

    /// <summary>Puts everything where it is when the panel is the bar, 0, or open, 1, without any movement left.</summary>
    private void Rest(double at)
    {
        _growth.SnapTo(at);
        _pose.SnapTo(at);
        foreach (var part in Parts())
        {
            part.Spring.SnapTo(at);
        }
    }

    /// <summary>What comes in piece by piece, with a part for every tab without chips there is.</summary>
    private IEnumerable<Part> Parts()
    {
        var plainTabs = _viewModel?.PlainTabs.Count ?? 0;
        while (_tabs.Count < plainTabs)
        {
            // A tab that is new in an open panel is simply there.
            var part = new Part(Math.Min(TabsFrom + (TabsApart * _tabs.Count), TabsUntil));
            part.Spring.SnapTo(part.Target(_growth.Position));
            _tabs.Add(part);
        }

        return _tabs.Take(plainTabs).Concat([_buttons, _pageHead, _page]);
    }

    /// <summary>Gives the panel the place and the look that belong to how far it has grown.</summary>
    private void Apply()
    {
        _ = Parts();
        var progress = Math.Clamp(_growth.Position, 0, 1 + PanelPlacement.Overshoot);
        var rectangle = new Rect(
            Mix(_bar.X, _panel.X, progress),
            Mix(_bar.Y, _panel.Y, progress),
            Math.Max(0, Mix(_bar.Width, _panel.Width, progress)),
            Math.Max(0, Mix(_bar.Height, _panel.Height, progress)));
        PanelRoot.Margin = new Thickness(rectangle.X, rectangle.Y, 0, 0);
        PanelRoot.Width = rectangle.Width;
        PanelRoot.Height = rectangle.Height;

        ArrangeHead();

        // The page is laid out once, for the open panel, and shows as much of itself as the panel has grown.
        // A head of several rows is higher than the bar the panel starts as, and must not count as that low.
        var head = Rows is { RowCount: > 1 } rows
            ? rows.NeededHeight + TabArea.Margin.Top + TabArea.Margin.Bottom
            : Header.Bounds.Height > 0 ? Header.Bounds.Height : _bar.Height - (2 * Edge);
        var page = new Size(Math.Max(0, _panel.Width - (2 * Edge)), Math.Max(0, _panel.Height - (2 * Edge) - head));
        var room = new Size(Math.Max(0, rectangle.Width - (2 * Edge)), Math.Max(0, rectangle.Height - (2 * Edge) - head));
        Body.Width = page.Width;
        Body.Height = page.Height;
        Canvas.SetLeft(Body, _side switch
        {
            PanelGrowth.Left => room.Width - page.Width,
            PanelGrowth.BothSides => (room.Width - page.Width) / 2,
            _ => 0,
        });
        Canvas.SetTop(Body, _growsUp ? room.Height - page.Height : 0);

        // The tabs and the buttons come from the side they are at, the page from the head.
        Reveal(HeaderButtons, _buttons, new Vector(HeadShift, 0));
        if (Tabs.ContainerFromItem(TabSeparator.Instance) is { } separator)
        {
            Reveal(separator, _tabs.Count > 0 ? _tabs[0] : _buttons, new Vector(-HeadShift, 0));
        }

        for (var index = 0; index < (_viewModel?.PlainTabs.Count ?? 0); index++)
        {
            if (FindTab(_viewModel!.PlainTabs[index]) is { } tab)
            {
                Reveal(tab, _tabs[index], new Vector(-HeadShift, 0));
                tab.IsHitTestVisible = HeaderButtons.Opacity > 0;
            }
        }

        // A chip that has no room in the first row starts where the bar has it, and moves to its row early on.
        var onItsWay = 1 - Math.Clamp(progress / ButtonsFrom, 0, 1);
        foreach (var widget in _viewModel?.StatusTabs ?? [])
        {
            if (FindTab(widget) is { } tab)
            {
                Shift(tab, (Rows?.ToSingleRow(tab) ?? default) * onItsWay);
            }
        }

        var fromTheHead = new Vector(0, _growsUp ? PageShift : -PageShift);
        Reveal(PageCard, _pageHead, fromTheHead);
        Reveal(PageHead, _pageHead, fromTheHead);
        Reveal(Page, _page, fromTheHead);
        ResizeThumb.Opacity = Page.Opacity;

        // What cannot be seen yet must not be clicked either.
        HeaderButtons.IsHitTestVisible = HeaderButtons.Opacity > 0;
        BodyHost.IsHitTestVisible = Page.Opacity > 0;

        PlaceMark();

        // The animal stands up as the panel opens, and ducks again as it closes.
        Logo.Raised = _pose.Position;
        PanelRoot.Opacity = Mix(Math.Clamp(BarOpacity, 0, 1) * BarSurfaceOpacity, 1, Math.Clamp(progress / OpaqueFrom, 0, 1));
    }

    /// <summary>Gives the tabs their width and keeps the logo and the buttons in the first of their rows.</summary>
    private void ArrangeHead()
    {
        TabArea.Width = Math.Max(0, _panel.Width - (2 * Edge) - TabArea.Margin.Left - TabArea.Margin.Right);
        if (Rows is not { } rows)
        {
            return;
        }

        rows.Upwards = _growsUp;
        rows.FirstRowEnd = Math.Max(0, HeaderButtons.DesiredSize.Width - TabArea.Margin.Right);

        // With a single row everything takes the height of the head, as there is nothing to keep apart.
        var several = rows.RowCount > 1;
        var edge = !several ? VerticalAlignment.Stretch : _growsUp ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        LogoPlace.VerticalAlignment = edge;
        LogoPlace.Height = several ? rows.RowHeight : double.NaN;
        HeaderButtons.VerticalAlignment = edge;
        HeaderButtons.Height = several ? rows.RowHeight + TabArea.Margin.Top + TabArea.Margin.Bottom : double.NaN;
    }

    // A part that is on its way is a little off its place, towards where it comes from.
    private static void Reveal(Control control, Part part, Vector from)
    {
        var shown = part.Spring.Position;
        control.Opacity = Math.Clamp(shown, 0, 1);
        Shift(control, Math.Abs(1 - shown) < 0.001 ? default : from * (1 - shown));
    }

    private static void Shift(Control control, Vector by)
    {
        if (by == default)
        {
            control.RenderTransform = null;
            return;
        }

        if (control.RenderTransform is not TranslateTransform shift)
        {
            control.RenderTransform = shift = new TranslateTransform();
        }

        shift.X = by.X;
        shift.Y = by.Y;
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
        if (!e.GetCurrentPoint(Tabs).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragCandidate = FindTab(e.Source as StyledElement);
        _dragStart = e.GetPosition(Tabs);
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
            || !e.GetCurrentPoint(Tabs).Properties.IsLeftButtonPressed
            || DataContext is not PanelViewModel viewModel)
        {
            return;
        }

        var position = e.GetPosition(Tabs);
        if (!entry.IsDragging)
        {
            if (Math.Abs(position.X - _dragStart.X) < DragThreshold && Math.Abs(position.Y - _dragStart.Y) < RowDragThreshold)
            {
                return;
            }

            e.Pointer.Capture(Tabs);
            entry.IsDragging = true;
        }

        // The tab moves to the place of the one the pointer is over; the others make room right away. Only
        // tabs of its own kind have a place for it: the others stay before or after it.
        for (var index = 0; index < Tabs.ItemCount; index++)
        {
            if (Tabs.ContainerFromIndex(index) is { DataContext: WidgetEntryViewModel target } container
                && target.HasStatus == entry.HasStatus
                && container.TranslatePoint(default, Tabs) is { } corner
                && new Rect(corner, container.Bounds.Size).Contains(position))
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
        var moved = new Vector((cursor.X - _resizeStartCursor.X) / DesktopScaling, (cursor.Y - _resizeStartCursor.Y) / DesktopScaling);
        var wider = _side switch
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

    private void OnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Grip).Properties.IsLeftButtonPressed)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(Grip);
        _moveStartCursor = ScreenPoint(e);
        _hasMoved = false;
        MoveStarted?.Invoke(this, _moveStartCursor.Value);
    }

    // The window moves under the pointer, so only the place on the screen says how far it went.
    private void OnGripMoved(object? sender, PointerEventArgs e)
    {
        if (_moveStartCursor is not { } start)
        {
            return;
        }

        var cursor = ScreenPoint(e);
        if (cursor == start && !_hasMoved)
        {
            return;
        }

        _hasMoved = true;
        MoveRequested?.Invoke(this, cursor);
    }

    private void OnGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_moveStartCursor is null)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(null);
        EndMove();
    }

    private void EndMove()
    {
        if (_moveStartCursor is null)
        {
            return;
        }

        _moveStartCursor = null;
        if (_hasMoved)
        {
            MoveCommitted?.Invoke(this, EventArgs.Empty);
        }
    }

    private PixelPoint ScreenPoint(PointerEventArgs e) => this.PointToScreen(e.GetPosition(this));

    /// <summary>Something that shows once the panel has grown far enough for it.</summary>
    /// <param name="from">How far the panel has to have grown, from 0 to 1.</param>
    private sealed class Part(double from)
    {
        public Spring Spring { get; } = new();

        public double Target(double grown) => grown >= from ? 1 : 0;
    }
}

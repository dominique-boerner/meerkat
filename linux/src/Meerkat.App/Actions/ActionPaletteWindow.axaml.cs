using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Meerkat.Abstractions;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;

namespace Meerkat.App.Actions;

/// <summary>
/// The window of the action search. Unlike the status bar it takes the keyboard, as it is typed into,
/// and it goes away as soon as the user turns to something else.
/// </summary>
public partial class ActionPaletteWindow : Window
{
    private readonly ActionPaletteViewModel _viewModel;
    private readonly IWindowSystem _windowSystem;

    private DispatcherTimer? _closeTimer;
    private PixelRect _clickable;
    private bool _isClosing;
    private bool _wasActive;

    public ActionPaletteWindow()
        : this(new ActionPaletteViewModel([], []), NoWindowSystem.Instance)
    {
    }

    public ActionPaletteWindow(ActionPaletteViewModel viewModel, IWindowSystem windowSystem)
    {
        _viewModel = viewModel;
        _windowSystem = windowSystem;
        InitializeComponent();
        DataContext = viewModel;
        UpdatePlaceholder();

        // Ahead of the field, which would otherwise take the arrows and Enter for itself.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Input.TextChanged += (_, _) => UpdatePlaceholder();
        LayoutUpdated += (_, _) => UpdateClickableArea();
        viewModel.CloseRequested += OnCloseRequested;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    public static WidgetSeverity WarningSeverity => WidgetSeverity.Warning;

    public static WidgetSeverity ErrorSeverity => WidgetSeverity.Error;

    /// <summary>Shows the palette in the middle of the monitor the pointer is on, and gives it the keyboard.</summary>
    public void Open()
    {
        var monitor = MonitorLocator.At(MonitorLocator.From(Screens), _windowSystem.GetPointerPosition());
        var area = monitor.WorkingArea;
        var left = area.X + (int)Math.Round((area.Width - (Width * monitor.Scaling)) / 2);

        // The height follows the list; only the top is fixed, so that the field does not move while typing.
        Position = new PixelPoint(left, area.Y + (area.Height / 5));
        _windowSystem.Configure(this, OverlayWindowKind.Panel);
        Show();
        _windowSystem.Configure(this, OverlayWindowKind.Panel);
        var top = area.Y + Math.Max(0, (int)Math.Round((area.Height - (Bounds.Height * monitor.Scaling)) / 2));
        Position = new PixelPoint(left, top);
        _windowSystem.Activate(this);
        Input.Focus();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Input.Focus();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsActiveProperty)
        {
            return;
        }

        if (IsActive)
        {
            _wasActive = true;
            Input.Focus();
        }
        else if (_wasActive)
        {
            // The palette belongs to the moment it was called up; left behind it would only cover the screen.
            // Posted, as a window must not be closed while the activation is still being handed on.
            Dispatcher.UIThread.Post(CloseOnce);
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        _isClosing = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closeTimer?.Stop();
        _viewModel.CloseRequested -= OnCloseRequested;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Dispose();
        base.OnClosed(e);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _viewModel.Move(1);
                break;
            case Key.Up:
                _viewModel.Move(-1);
                break;
            case Key.Enter:
                _ = _viewModel.AcceptAsync();
                break;
            case Key.Escape:
                _viewModel.Back();
                break;

            // An empty field has nothing left to delete, so the key takes back the step before it instead.
            case Key.Back when string.IsNullOrEmpty(Input.Text) && _viewModel.Stage == PaletteStage.Targets:
                _viewModel.Back();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void UpdatePlaceholder() => PlaceholderBlock.IsVisible = string.IsNullOrEmpty(Input.Text) && _viewModel.IsChoosing;

    // The room around the card only holds its shadow; a click there belongs to the window below.
    private void UpdateClickableArea()
    {
        var area = PixelRect.FromRect(Card.Bounds, RenderScaling);
        if (area.Width > 0 && area != _clickable)
        {
            _clickable = area;
            _windowSystem.SetClickableArea(this, [area]);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ActionPaletteViewModel.SelectedRow))
        {
            // The containers of a list that was just replaced do not exist yet.
            Dispatcher.UIThread.Post(BringSelectionIntoView, DispatcherPriority.Loaded);
        }
        else if (e.PropertyName == nameof(ActionPaletteViewModel.Stage))
        {
            UpdatePlaceholder();
            Input.Focus();
        }
    }

    private void BringSelectionIntoView()
    {
        if (_viewModel.SelectedRow is not { } row)
        {
            return;
        }

        if (_viewModel.Rows.FirstOrDefault(candidate => candidate.IsAvailable) == row)
        {
            // Above the first row there is only its heading, which belongs into view with it.
            RowsScroll.ScrollToHome();
        }
        else
        {
            RowsList.ContainerFromItem(row)?.BringIntoView();
        }
    }

    private void OnRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left && sender is Control { DataContext: PaletteRowViewModel { IsAvailable: true } row })
        {
            _viewModel.Select(row);
            _ = _viewModel.AcceptAsync();
        }
    }

    private void OnAcceptClick(object? sender, RoutedEventArgs e) => _ = _viewModel.AcceptAsync();

    private void OnBackClick(object? sender, RoutedEventArgs e) => _viewModel.Back();

    private void OnCloseRequested(object? sender, TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            CloseOnce();
            return;
        }

        _closeTimer = new DispatcherTimer(delay, DispatcherPriority.Normal, (_, _) => CloseOnce());
    }

    private void CloseOnce()
    {
        _closeTimer?.Stop();
        if (!_isClosing)
        {
            _isClosing = true;
            Close();
        }
    }
}

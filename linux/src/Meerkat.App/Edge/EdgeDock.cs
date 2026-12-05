using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;

namespace Meerkat.App.Edge;

/// <summary>What stands in for the status bar in the edge button mode: the strip, the button and their behaviour.</summary>
internal sealed class EdgeDock
{
    private readonly EdgeStripWindow _strip;
    private readonly EdgeButtonWindow _button;
    private readonly EdgeHover _hover;
    private ScreenInfo? _monitor;
    private bool _isArmed;

    /// <param name="after">The clock of <see cref="EdgeHover"/>; tests bring their own.</param>
    public EdgeDock(IWindowSystem windowSystem, Func<TimeSpan, Action, IDisposable>? after = null)
    {
        _strip = new EdgeStripWindow(windowSystem);
        _button = new EdgeButtonWindow(windowSystem);
        _hover = new EdgeHover(after ?? After);
        _hover.ShowRequested += pointer =>
        {
            _button.Place(PlaceButton(pointer));
            _button.Reveal();
        };
        _hover.Moved += FollowAlongTheEdge;
        _hover.HideRequested += _button.Conceal;
        _hover.OpenRequested += () => OpenRequested?.Invoke(this, EventArgs.Empty);

        _strip.PointerEntered += (_, e) =>
        {
            // With a mouse button held the user is dragging something, not asking for Meerkat.
            if (!IsDragging(_strip, e))
            {
                _hover.StripEntered(GetHeight(e));
            }
        };
        _strip.PointerMoved += (_, e) => _hover.StripMoved(GetHeight(e));
        _strip.PointerExited += (_, _) => _hover.StripExited();
        _button.PointerEntered += (_, e) =>
        {
            if (!IsDragging(_button, e))
            {
                _hover.ButtonEntered();
            }
        };
        _button.PointerExited += (_, _) => _hover.ButtonExited();

        // Only a click on the button opens. One on the strip does not: it is more likely meant for what
        // lies there, such as a scroll bar.
        _button.PointerReleased += (_, e) => OnReleased(e);
    }

    public event EventHandler? OpenRequested;

    internal EdgeStripWindow Strip => _strip;

    internal EdgeButtonWindow Button => _button;

    public double Opacity
    {
        set => _button.FaceOpacity = value;
    }

    /// <summary>Moves to the monitor at the outer edge; called again whenever the monitors change.</summary>
    public void SetMonitor(ScreenInfo monitor)
    {
        if (_monitor == monitor)
        {
            return;
        }

        _monitor = monitor;
        _strip.Place(EdgeGeometry.Strip(monitor));
        if (_isArmed)
        {
            _hover.Arm();
        }
    }

    public void SetAttention(EdgeAttention attention) => _button.SetAttention(attention);

    /// <summary>Starts watching the edge.</summary>
    public void Arm()
    {
        if (_isArmed || _monitor is null)
        {
            return;
        }

        _isArmed = true;
        _hover.Arm();
        _strip.Reveal();
    }

    /// <summary>Takes strip and button off the screen.</summary>
    public void Disarm()
    {
        _isArmed = false;
        _hover.Reset();
        _strip.Hide();
    }

    /// <summary>Shows the button for a moment in the middle of the edge, to say where it is.</summary>
    public void Peek()
    {
        if (_isArmed)
        {
            var strip = EdgeGeometry.Strip(_monitor!);
            _hover.Peek(strip.Y + (strip.Height / 2));
        }
    }

    public void Close()
    {
        Disarm();
        _button.Close();
        _strip.Close();
    }

    private static IDisposable After(TimeSpan delay, Action action) => DispatcherTimer.RunOnce(action, delay);

    private static bool IsDragging(Window window, PointerEventArgs e)
    {
        var buttons = e.GetCurrentPoint(window).Properties;
        return buttons.IsLeftButtonPressed || buttons.IsRightButtonPressed || buttons.IsMiddleButtonPressed;
    }

    // Where on the screen the pointer is, from what the strip itself was told; nothing else is asked.
    private int GetHeight(PointerEventArgs e) => _strip.Position.Y + (int)(e.GetPosition(_strip).Y * _strip.RenderScaling);

    private Avalonia.PixelRect PlaceButton(int pointer) =>
        EdgeGeometry.Button(EdgeGeometry.Strip(_monitor!), _monitor!.Scaling, pointer);

    // The button keeps up with a pointer that moved well away from it along the edge.
    private void FollowAlongTheEdge(int pointer)
    {
        var current = _button.Target;
        if (Math.Abs(pointer - (current.Y + (current.Height / 2))) > current.Height * 3 / 4)
        {
            _button.Place(PlaceButton(pointer));
        }
    }

    private void OnReleased(PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            e.Handled = true;
            _hover.Clicked();
        }
    }
}

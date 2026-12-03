namespace Meerkat.App.Edge;

/// <summary>
/// Decides when the button at the screen edge comes, goes and opens the panel. It only knows what the strip
/// and the button tell it about the pointer: under XWayland nobody can say where the pointer is while it is
/// over other windows, so it is never asked for.
/// </summary>
/// <param name="after">Runs an action once after a time; disposing of what it returns calls it off.</param>
internal sealed class EdgeHover(Func<TimeSpan, Action, IDisposable> after)
{
    /// <summary>How long the pointer has to stay at the edge before the button comes; passing by does nothing.</summary>
    public static readonly TimeSpan ShowDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>How long the pointer has to rest on the button before the panel opens.</summary>
    public static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>How long the button waits after the pointer left, so that a shaking hand does not lose it.</summary>
    public static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(350);

    /// <summary>How long the button stays for a pointer that is merely parked at the edge beside it.</summary>
    public static readonly TimeSpan ParkedTimeout = TimeSpan.FromSeconds(4);

    /// <summary>How long the button shows itself when asked to, to say where it is.</summary>
    public static readonly TimeSpan PeekDuration = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// For how long the strip is not listened to after it appeared. A pointer that happens to rest there then,
    /// as after closing the panel at the edge, must not bring the button back until it has left and returned.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(700);

    private IDisposable? _showing;
    private IDisposable? _opening;
    private IDisposable? _hiding;
    private IDisposable? _settling;
    private bool _isOnStrip;
    private bool _isOnButton;
    private bool _isIgnored;
    private int _pointer;

    /// <summary>The button is to appear, level with this height in pixels of the screen.</summary>
    public event Action<int>? ShowRequested;

    /// <summary>The pointer moved along the edge while the button waits beside it.</summary>
    public event Action<int>? Moved;

    public event Action? HideRequested;

    public event Action? OpenRequested;

    public bool IsShown { get; private set; }

    /// <summary>Starts over, as when the strip has just appeared.</summary>
    public void Arm()
    {
        Reset();
        _settling = after(SettleTime, () => _settling = null);
    }

    /// <summary>Calls everything off and takes the button away.</summary>
    public void Reset()
    {
        Cancel(ref _settling);
        _isOnStrip = false;
        _isIgnored = false;
        Hide();
    }

    public void StripEntered(int pointer)
    {
        _isOnStrip = true;
        _isIgnored = _settling is not null;
        _pointer = pointer;
        if (_isIgnored)
        {
            return;
        }

        if (IsShown)
        {
            WaitBesideTheButton();
        }
        else
        {
            Cancel(ref _showing);
            _showing = after(ShowDelay, () => Show(_pointer));
        }
    }

    public void StripMoved(int pointer)
    {
        _pointer = pointer;
        if (!_isOnStrip || _isIgnored)
        {
            return;
        }

        if (IsShown)
        {
            if (!_isOnButton)
            {
                Moved?.Invoke(pointer);
                WaitBesideTheButton();
            }
        }
        else
        {
            // The button left a parked pointer; moving again asks for it anew.
            _showing ??= after(ShowDelay, () => Show(_pointer));
        }
    }

    public void StripExited()
    {
        var wasListenedTo = _isOnStrip && !_isIgnored;
        _isOnStrip = false;
        _isIgnored = false;
        Cancel(ref _showing);
        if (wasListenedTo && IsShown && !_isOnButton)
        {
            LeaveSoon(HideDelay);
        }
    }

    public void ButtonEntered()
    {
        // Right after the strip appeared the button can only be peeking; a pointer found under it asked for nothing.
        if (!IsShown || _settling is not null)
        {
            return;
        }

        _isOnButton = true;
        Cancel(ref _hiding);
        Cancel(ref _opening);
        _opening = after(OpenDelay, Open);
    }

    public void ButtonExited()
    {
        if (!_isOnButton)
        {
            return;
        }

        _isOnButton = false;
        Cancel(ref _opening);
        if (!IsShown)
        {
            return;
        }

        if (_isOnStrip)
        {
            WaitBesideTheButton();
        }
        else
        {
            LeaveSoon(HideDelay);
        }
    }

    /// <summary>A click on the button.</summary>
    public void Clicked()
    {
        if (IsShown)
        {
            Open();
        }
    }

    /// <summary>Shows the button for a moment without the pointer, to say where it is.</summary>
    public void Peek(int height)
    {
        if (!IsShown)
        {
            Show(height);
            LeaveSoon(PeekDuration);
        }
    }

    private void Show(int pointer)
    {
        Cancel(ref _showing);
        IsShown = true;
        ShowRequested?.Invoke(pointer);
        if (_isOnStrip && !_isOnButton)
        {
            WaitBesideTheButton();
        }
    }

    private void Open()
    {
        Hide();
        OpenRequested?.Invoke();
    }

    private void Hide()
    {
        Cancel(ref _showing);
        Cancel(ref _opening);
        Cancel(ref _hiding);
        _isOnButton = false;
        if (IsShown)
        {
            IsShown = false;
            HideRequested?.Invoke();
        }
    }

    private void WaitBesideTheButton() => LeaveSoon(ParkedTimeout);

    private void LeaveSoon(TimeSpan delay)
    {
        Cancel(ref _hiding);
        _hiding = after(delay, Hide);
    }

    private static void Cancel(ref IDisposable? pending)
    {
        pending?.Dispose();
        pending = null;
    }
}

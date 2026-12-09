using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Meerkat.App.Overlay;

/// <summary>
/// Holds a chip of the bar that comes and goes. A chip that appears grows to its width and fades in, one
/// that goes shrinks and fades out, so that the bar changes its length without anything in it jumping.
/// </summary>
public sealed class Collapsing : Decorator
{
    public static readonly StyledProperty<bool> IsShownProperty =
        AvaloniaProperty.Register<Collapsing, bool>(nameof(IsShown));

    public static readonly StyledProperty<bool> PulsesProperty =
        AvaloniaProperty.Register<Collapsing, bool>(nameof(Pulses));

    /// <summary>
    /// Asked each time a chip is about to move: whether the user wants things to move at all. Set once on
    /// the window; without it nothing moves, which is what a test wants.
    /// </summary>
    public static readonly AttachedProperty<Func<bool>?> MovesProperty =
        AvaloniaProperty.RegisterAttached<Collapsing, Control, Func<bool>?>("Moves", inherits: true);

    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(360);

    private double _progress;
    private bool _isAttached;

    // The movement that is under way: from where to where, and since when by the clock of the frames.
    private bool _isMoving;
    private double _from;
    private double _to;
    private TimeSpan? _started;

    static Collapsing()
    {
        ClipToBoundsProperty.OverrideDefaultValue<Collapsing>(true);
        AffectsMeasure<Collapsing>(ChildProperty);
        IsShownProperty.Changed.AddClassHandler<Collapsing>((collapsing, _) => collapsing.OnShownChanged());
        PulsesProperty.Changed.AddClassHandler<Collapsing>((collapsing, _) => collapsing.OnPulsesChanged());
    }

    public bool IsShown
    {
        get => GetValue(IsShownProperty);
        set => SetValue(IsShownProperty, value);
    }

    /// <summary>Sets the class "pulse" for as long, which the styles of the bar answer with one beat of the dot.</summary>
    public bool Pulses
    {
        get => GetValue(PulsesProperty);
        set => SetValue(PulsesProperty, value);
    }

    /// <summary>How much of the chip shows, from 0 to 1.</summary>
    internal double Progress => _progress;

    /// <summary>The width the chip has when all of it shows, whatever shows of it now.</summary>
    internal double FullWidth => Child?.DesiredSize.Width ?? 0;

    /// <summary>True while the chip is on its way in or out.</summary>
    internal bool IsMoving => _isMoving;

    public static void SetMoves(Control control, Func<bool>? value) => control.SetValue(MovesProperty, value);

    public static Func<bool>? GetMoves(Control control) => control.GetValue(MovesProperty);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // A chip that is there when the bar appears is simply there.
        _isAttached = true;
        Set(IsShown ? 1 : 0);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isAttached = false;
        _isMoving = false;
        base.OnDetachedFromVisualTree(e);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not { } child)
        {
            return default;
        }

        // The chip is measured at its full width whatever shows of it: its text is not laid out anew
        // while it grows, and the bar knows how long it gets before it is unfolded.
        child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        return new Size(child.DesiredSize.Width * _progress, child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(new Rect(0, 0, Child.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }

    private bool Moves => _isAttached && GetMoves(this)?.Invoke() == true;

    private void OnShownChanged()
    {
        var target = IsShown ? 1.0 : 0.0;
        if (!Moves || TopLevel.GetTopLevel(this) is not { } window)
        {
            _isMoving = false;
            Set(target);
            return;
        }

        // From where it is: a chip that was on its way in when it has to go turns round.
        _from = _progress;
        _to = target;
        _started = null;
        if (!_isMoving)
        {
            _isMoving = true;

            // Frame by frame with the screen. A timer of its own runs beside the frames and stutters.
            window.RequestAnimationFrame(OnFrame);
        }
    }

    private void OnFrame(TimeSpan now)
    {
        if (!_isMoving)
        {
            return;
        }

        _started ??= now;
        var time = Math.Clamp((now - _started.Value) / Duration, 0, 1);
        if (time >= 1 || TopLevel.GetTopLevel(this) is not { } window)
        {
            _isMoving = false;
            Set(_to);
            return;
        }

        Set(_from + ((_to - _from) * Ease(time)));
        window.RequestAnimationFrame(OnFrame);
    }

    private void OnPulsesChanged() => Classes.Set("pulse", Pulses && Moves);

    private void Set(double progress)
    {
        _progress = Math.Clamp(progress, 0, 1);

        // The chip is there before it can be read: it fades in over the second half of the way, when
        // most of it has room, and is gone over the first half of the way out.
        Opacity = Math.Clamp((_progress - 0.35) / 0.65, 0, 1);

        // What does not show takes no click and is not read out. It stays measured all the same.
        IsHitTestVisible = IsShown;
        if (Child is { } child)
        {
            AutomationProperties.SetAccessibilityView(child, IsShown ? AccessibilityView.Default : AccessibilityView.Raw);
        }

        InvalidateMeasure();
    }

    // Fast at first and slowing into its place.
    private static double Ease(double time) => 1 - Math.Pow(1 - time, 3);
}

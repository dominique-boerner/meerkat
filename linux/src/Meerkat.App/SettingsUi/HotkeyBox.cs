using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Meerkat.App.Hotkeys;
using Key = System.Windows.Input.Key;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace Meerkat.App.SettingsUi;

/// <summary>
/// A field that records a key combination instead of accepting typed text: click it, press the
/// combination, done. Escape or moving the focus away keeps the previous value.
/// </summary>
[PseudoClasses(":recording")]
public sealed class HotkeyBox : TemplatedControl
{
    public static readonly StyledProperty<string> HotkeyProperty =
        AvaloniaProperty.Register<HotkeyBox, string>(nameof(Hotkey), string.Empty, defaultBindingMode: BindingMode.TwoWay);

    public static readonly DirectProperty<HotkeyBox, bool> IsRecordingProperty =
        AvaloniaProperty.RegisterDirect<HotkeyBox, bool>(nameof(IsRecording), box => box.IsRecording);

    public static readonly DirectProperty<HotkeyBox, string> DisplayTextProperty =
        AvaloniaProperty.RegisterDirect<HotkeyBox, string>(nameof(DisplayText), box => box.DisplayText);

    private const string RecordingPrompt = "Press a combination …";
    private const string EmptyText = "Not set";

    private bool _isRecording;
    private string _displayText = EmptyText;
    private ModifierKeys _held;

    static HotkeyBox()
    {
        FocusableProperty.OverrideDefaultValue<HotkeyBox>(true);
        HotkeyProperty.Changed.AddClassHandler<HotkeyBox>((box, _) => box.UpdateDisplayText());
    }

    /// <summary>Raised when recording starts; the application's own hotkeys must be ignored meanwhile.</summary>
    public event EventHandler? RecordingStarted;

    public event EventHandler? RecordingStopped;

    public string Hotkey
    {
        get => GetValue(HotkeyProperty);
        set => SetValue(HotkeyProperty, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        private set
        {
            SetAndRaise(IsRecordingProperty, ref _isRecording, value);
            PseudoClasses.Set(":recording", value);
        }
    }

    /// <summary>What the field shows: the hotkey, or feedback on the combination being pressed.</summary>
    public string DisplayText
    {
        get => _displayText;
        private set => SetAndRaise(DisplayTextProperty, ref _displayText, value);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            Focus();
            StartRecording();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // The keys and modifiers of Avalonia carry the numbers of those of WPF.
        var key = (Key)(int)e.Key;
        var modifiers = (ModifierKeys)(int)e.KeyModifiers;

        if (!IsRecording)
        {
            // Keyboard users start recording the way they would press a button.
            if (e.Key is Avalonia.Input.Key.Enter or Avalonia.Input.Key.Space && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                StartRecording();
            }

            return;
        }

        if (e.Key == Avalonia.Input.Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            // Let the focus move on; losing it ends the recording.
            return;
        }

        e.Handled = true;
        if (e.Key == Avalonia.Input.Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            StopRecording();
        }
        else if (HotkeyGesture.TryCreate(key, modifiers, out var gesture))
        {
            Hotkey = gesture.ToString();
            StopRecording();
        }
        else
        {
            // X11 reports the modifiers as they were before the key went down.
            _held = modifiers | ModifierOf(e.Key);
            UpdateDisplayText();
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (IsRecording)
        {
            // Releasing a modifier changes what is still being held.
            e.Handled = true;
            _held = (ModifierKeys)(int)e.KeyModifiers & ~ModifierOf(e.Key);
            UpdateDisplayText();
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        StopRecording();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StopRecording();
    }

    private static ModifierKeys ModifierOf(Avalonia.Input.Key key) => key switch
    {
        Avalonia.Input.Key.LeftCtrl or Avalonia.Input.Key.RightCtrl => ModifierKeys.Control,
        Avalonia.Input.Key.LeftShift or Avalonia.Input.Key.RightShift => ModifierKeys.Shift,
        Avalonia.Input.Key.LeftAlt or Avalonia.Input.Key.RightAlt => ModifierKeys.Alt,
        Avalonia.Input.Key.LWin or Avalonia.Input.Key.RWin => ModifierKeys.Windows,
        _ => ModifierKeys.None,
    };

    // What Windows calls the Windows key is the Meta key here.
    private static string ForDisplay(string text) => text.Replace("Win+", "Meta+", StringComparison.Ordinal);

    private void StartRecording()
    {
        if (IsRecording)
        {
            return;
        }

        _held = ModifierKeys.None;
        IsRecording = true;
        UpdateDisplayText();
        RecordingStarted?.Invoke(this, EventArgs.Empty);
    }

    private void StopRecording()
    {
        if (!IsRecording)
        {
            return;
        }

        IsRecording = false;
        UpdateDisplayText();
        RecordingStopped?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateDisplayText()
    {
        if (!IsRecording)
        {
            DisplayText = string.IsNullOrEmpty(Hotkey) ? EmptyText : ForDisplay(Hotkey);
        }
        else
        {
            // Echo the modifiers already held, so it is obvious that the field is listening.
            var held = HotkeyGesture.FormatModifiers(_held);
            DisplayText = held.Length > 0 ? $"{ForDisplay(held + "+")}…" : RecordingPrompt;
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Meerkat.Platform;

namespace Meerkat.App.SettingsUi;

/// <summary>
/// A field that records a key combination instead of accepting typed text: click it, press the
/// combination, done. Escape or moving the focus away keeps the previous value.
/// </summary>
[PseudoClasses(":recording", ":signs")]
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
    private ShortcutModifiers _held;

    static HotkeyBox()
    {
        FocusableProperty.OverrideDefaultValue<HotkeyBox>(true);
        HotkeyProperty.Changed.AddClassHandler<HotkeyBox>((box, _) => box.UpdateDisplayText());
    }

    public HotkeyBox()
    {
        // Where the keys are named by the signs on them, as on a Mac, so that the theme can draw them in a font that has them.
        PseudoClasses.Set(":signs", OperatingSystem.IsMacOS());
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

        // The modifiers of Avalonia carry the numbers of those of the platform.
        var modifiers = (ShortcutModifiers)(int)e.KeyModifiers;

        if (!IsRecording)
        {
            // Keyboard users start recording the way they would press a button.
            if (e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                StartRecording();
            }

            return;
        }

        if (e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            // Let the focus move on; losing it ends the recording.
            return;
        }

        e.Handled = true;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            StopRecording();
        }
        else if (ShortcutGesture.TryCreate(e.Key.ToString(), modifiers, out var gesture))
        {
            Hotkey = gesture.ToString();
            StopRecording();
        }
        else
        {
            // Some systems report the modifiers as they were before the key went down.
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
            _held = (ShortcutModifiers)(int)e.KeyModifiers & ~ModifierOf(e.Key);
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

    private static ShortcutModifiers ModifierOf(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => ShortcutModifiers.Control,
        Key.LeftShift or Key.RightShift => ShortcutModifiers.Shift,
        Key.LeftAlt or Key.RightAlt => ShortcutModifiers.Alt,
        Key.LWin or Key.RWin => ShortcutModifiers.Meta,
        _ => ShortcutModifiers.None,
    };

    private void StartRecording()
    {
        if (IsRecording)
        {
            return;
        }

        _held = ShortcutModifiers.None;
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
            // The value keeps the names of the settings file; shown are those of the keyboard.
            DisplayText = string.IsNullOrEmpty(Hotkey) ? EmptyText : ShortcutGesture.ToDisplayText(Hotkey);
        }
        else
        {
            // Echo the modifiers already held, so it is obvious that the field is listening.
            var held = ShortcutGesture.DisplayModifiers(_held);
            DisplayText = held.Length > 0 ? $"{held}…" : RecordingPrompt;
        }
    }
}

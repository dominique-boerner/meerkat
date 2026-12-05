using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Meerkat.App.SettingsUi;

public partial class SettingsWindow : Window
{
    public static readonly StyledProperty<IReadOnlyDictionary<string, string>?> ShortcutsProperty =
        AvaloniaProperty.Register<SettingsWindow, IReadOnlyDictionary<string, string>?>(nameof(Shortcuts));

    public static readonly StyledProperty<bool> CanConfigureShortcutsProperty =
        AvaloniaProperty.Register<SettingsWindow, bool>(nameof(CanConfigureShortcuts));

    private IDisposable? _hotkeySuspension;

    public SettingsWindow()
    {
        InitializeComponent();
        TitleBar.PointerPressed += OnTitleBarPressed;
        Closed += (_, _) => ResumeHotkeys();

        // Another page starts at its top, and a recording does not go on out of sight.
        DataContextChanged += (_, _) => ResumeHotkeys();
    }

    /// <summary>Raised when the user asks for the desktop's settings for the hotkeys.</summary>
    public event EventHandler? ConfigureShortcutsRequested;

    /// <summary>The keys the desktop gave the hotkeys, by their id.</summary>
    public IReadOnlyDictionary<string, string>? Shortcuts => GetValue(ShortcutsProperty);

    public bool CanConfigureShortcuts => GetValue(CanConfigureShortcutsProperty);

    public void ShowShortcuts(IReadOnlyDictionary<string, string> shortcuts, bool canConfigure)
    {
        SetValue(ShortcutsProperty, shortcuts);
        SetValue(CanConfigureShortcutsProperty, canConfigure);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // A field that records a hotkey keeps Esc for itself; anywhere else it closes the window.
        if (e.Key == Key.Escape && !e.Handled && _hotkeySuspension is null)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnConfigureShortcutsClick(object? sender, RoutedEventArgs e) => ConfigureShortcutsRequested?.Invoke(this, EventArgs.Empty);

    // Meerkat's own hotkeys must not act while the user presses a combination for one of them.
    private void OnHotkeyRecordingStarted(object? sender, EventArgs e) =>
        _hotkeySuspension ??= (DataContext as SettingsViewModel)?.SuspendHotkeys?.Invoke();

    private void OnHotkeyRecordingStopped(object? sender, EventArgs e) => ResumeHotkeys();

    private void ResumeHotkeys()
    {
        _hotkeySuspension?.Dispose();
        _hotkeySuspension = null;
    }
}

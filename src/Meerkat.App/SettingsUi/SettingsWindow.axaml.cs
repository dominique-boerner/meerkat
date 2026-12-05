using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Meerkat.App.SettingsUi;

public partial class SettingsWindow : Window
{
    private IDisposable? _hotkeySuspension;

    public SettingsWindow()
    {
        InitializeComponent();
        TitleBar.PointerPressed += OnTitleBarPressed;
        Closed += (_, _) => ResumeHotkeys();

        // Another page starts at its top, and a recording does not go on out of sight.
        DataContextChanged += (_, _) => ResumeHotkeys();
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

using Avalonia.Controls;

namespace Meerkat.Widgets.Notes.Views;

public sealed class NotesWidgetView : UserControl;
public sealed class NotesHeaderView : UserControl;
public sealed class NotesSettingsView : UserControl;

public sealed class QuickCaptureWindow : Window
{
    public QuickCaptureWindow(Scratchpad.CaptureKind kind, Func<string, Scratchpad.CaptureKind, bool> save) { }
    public void Show(Scratchpad.CaptureKind kind) => Show();
}

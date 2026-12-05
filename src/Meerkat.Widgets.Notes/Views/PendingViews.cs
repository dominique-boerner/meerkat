using Avalonia.Controls;
using Meerkat.Widgets.Notes.Scratchpad;

namespace Meerkat.Widgets.Notes.Views;

/// <summary>
/// Stands in the place of a view that is not ported to Avalonia yet. The views of WPF lie next to this
/// file as the model and are not built; the port of a view replaces the class of its name here.
/// </summary>
public abstract class PendingView : ContentControl
{
    protected PendingView() => Content = "This view is not ported to Avalonia yet.";
}

public sealed class NotesWidgetView : PendingView;

public sealed class NotesHeaderView : PendingView;

public sealed class NotesSettingsView : PendingView;

/// <summary>Stands in the place of the window that takes a note or a task from anywhere, which is not ported yet.</summary>
public sealed class QuickCaptureWindow : Window
{
    public QuickCaptureWindow(CaptureKind kind, Func<string, CaptureKind, bool> save)
    {
        _ = kind;
        _ = save;
        Content = "This window is not ported to Avalonia yet.";
    }

    public void Show(CaptureKind kind)
    {
        _ = kind;
        Show();
    }
}

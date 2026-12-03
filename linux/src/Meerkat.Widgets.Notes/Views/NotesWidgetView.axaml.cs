using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Widgets.Notes.Views;

public partial class NotesWidgetView : UserControl
{
    private NotesWidgetViewModel? _subscribed;
    private WindowBase? _window;
    private bool _nextCaretAtStart;

    public NotesWidgetView()
    {
        InitializeComponent();

        // Both have to come before the controls themselves react, as the preview events of Windows do.
        AddHandler(PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private NotesWidgetViewModel? ViewModel => DataContext as NotesWidgetViewModel;

    private IInputElement? FocusedElement => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null)
        {
            _subscribed.TitleEditRequested -= OnTitleEditRequested;
        }

        _subscribed = ViewModel;
        if (_subscribed is not null)
        {
            _subscribed.TitleEditRequested += OnTitleEditRequested;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as WindowBase;
        if (_window is not null)
        {
            _window.Deactivated += OnWindowDeactivated;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window is not null)
        {
            _window.Deactivated -= OnWindowDeactivated;
            _window = null;
        }
    }

    // Windows takes the keyboard focus away from a window that is left, which saves what is being typed.
    // Here the focus stays where it is, so leaving the window has to be noticed separately.
    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        var focused = FocusedElement;
        if (focused is TextBox { ContextFlyout.IsOpen: true })
        {
            return;
        }

        ViewModel?.CommitEditing();
        if (focused == TitleBox)
        {
            CommitTitle();
        }
    }

    // Clicking a block does not necessarily move the keyboard focus, so the block being edited would stay open.
    // Any click outside of its text field therefore ends the editing first.
    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // What opens above the page, such as the menu of the text field, belongs to no place on it.
        if (e.Source is Visual source
            && this.IsVisualAncestorOf(source)
            && source.FindAncestorOfType<TextBox>(includeSelf: true) is not { DataContext: BlockViewModel { IsEditing: true } })
        {
            // Nothing happens if no block is being edited.
            ViewModel?.CommitEditing();
        }
    }

    // The keys of the two kinds of text fields are looked at before the fields use them.
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source == TitleBox)
        {
            OnTitleKeyDown(e);
        }
        else if (e.Source is TextBox { DataContext: BlockViewModel } editor)
        {
            OnEditorKeyDown(editor, e);
        }
    }

    private void OnBlockClicked(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left && sender is Control { DataContext: BlockViewModel block })
        {
            ViewModel?.BeginEdit(block);
            e.Handled = true;
        }
    }

    private void OnAddBlockClicked(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            ViewModel?.AddBlockCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnAddAreaKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            ViewModel?.AddBlockCommand.Execute(null);
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            MoveFocus(AddArea, -1);
        }
    }

    // A block that has the keyboard focus without being edited: the arrow keys move on, Enter opens it.
    private void OnBlockKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source != sender || sender is not Control { DataContext: BlockViewModel block } element)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter or Key.F2:
                ViewModel?.BeginEdit(block);
                break;
            case Key.Down:
                MoveFocus(element, 1);
                break;
            case Key.Up:
                MoveFocus(element, -1);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // The blocks and the area below them, from top to bottom. Above the first one comes what Shift+Tab would reach.
    // (FocusManager.TryMoveFocus is no help: going forward it jumps over the blocks of a list.)
    private void MoveFocus(Control from, int step)
    {
        List<Control> stops =
        [
            TitleBox.IsVisible ? TitleBox : NewNoteButton,
            .. Enumerable.Range(0, BlockList.ItemCount).Select(BlockAt).OfType<Control>(),
            AddArea,
        ];
        var index = stops.IndexOf(from) + step;
        if (index >= 0 && index < stops.Count)
        {
            stops[index].Focus(NavigationMethod.Directional);
        }
    }

    // The block shown at a position; null for one that is not shown, such as the date line of today.
    private Control? BlockAt(int index) =>
        BlockList.ContainerFromIndex(index)?.GetVisualChildren().FirstOrDefault() is Control { IsVisible: true } block ? block : null;

    private void OnEditorShown(object? sender, RoutedEventArgs e) => FocusEditor(sender);

    private void OnEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
        {
            FocusEditor(sender);
        }
    }

    private void FocusEditor(object? sender)
    {
        if (sender is not TextBox { IsVisible: true, DataContext: BlockViewModel { IsEditing: true } } editor)
        {
            return;
        }

        // The field has only just become visible; it can take the focus once the layout has caught up.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (!editor.IsEffectivelyVisible || editor.DataContext is not BlockViewModel { IsEditing: true })
                {
                    return;
                }

                // Coming from the block below, the caret belongs at the end; coming from above, at the start.
                var caretAtStart = _nextCaretAtStart;
                _nextCaretAtStart = false;
                if (!editor.IsFocused)
                {
                    editor.Focus();
                    editor.CaretIndex = caretAtStart ? 0 : editor.Text?.Length ?? 0;
                    editor.BringIntoView();
                }
            },
            DispatcherPriority.Input);
    }

    private void OnEditorLostFocus(object? sender, RoutedEventArgs e)
    {
        // The menu of the field takes the focus while it is open; the editing goes on behind it.
        if (sender is TextBox { DataContext: BlockViewModel { IsEditing: true }, ContextFlyout: not { IsOpen: true } })
        {
            ViewModel?.CommitEditing();
        }
    }

    private void OnEditorKeyDown(TextBox editor, KeyEventArgs e)
    {
        if (ViewModel is not { } viewModel || editor.DataContext is not BlockViewModel block)
        {
            return;
        }

        var modifiers = e.KeyModifiers;
        var layout = editor.FindDescendantOfType<TextPresenter>()?.TextLayout;
        var line = layout?.GetLineIndexFromCharacterIndex(editor.CaretIndex, false) ?? 0;
        var lineCount = layout?.TextLines.Count ?? 1;
        var hasSelection = editor.SelectionStart != editor.SelectionEnd;
        switch (e.Key)
        {
            case Key.Escape:
                // Handled here so that Escape ends the editing instead of closing the panel.
                var index = viewModel.Blocks.IndexOf(block);
                viewModel.CommitEditing();
                FocusBlock(index);
                break;
            case Key.Enter when modifiers == KeyModifiers.Control:
                viewModel.CommitAndInsertBelow();
                break;
            case Key.Tab when modifiers == KeyModifiers.None:
                _nextCaretAtStart = true;
                viewModel.EditAdjacent(1);
                break;
            case Key.Tab when modifiers == KeyModifiers.Shift:
                viewModel.EditAdjacent(-1);
                break;

            // The arrow keys leave the block only from its first and last line, like the edge of a page.
            case Key.Down when modifiers == KeyModifiers.None && !hasSelection && line >= lineCount - 1:
                _nextCaretAtStart = true;
                viewModel.EditAdjacent(1);
                break;
            case Key.Up when modifiers == KeyModifiers.None && !hasSelection && line <= 0:
                viewModel.EditAdjacent(-1);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Gives the keyboard focus to a block that is shown rendered, so the keyboard can carry on from there.</summary>
    private void FocusBlock(int index) => Dispatcher.UIThread.Post(
        () =>
        {
            if (ViewModel is not { } viewModel || viewModel.Blocks.Count == 0)
            {
                AddArea.Focus(NavigationMethod.Directional);
                return;
            }

            (BlockAt(Math.Clamp(index, 0, viewModel.Blocks.Count - 1)) ?? AddArea).Focus(NavigationMethod.Directional);
        },
        DispatcherPriority.Input);

    private void OnTitleEditRequested(object? sender, EventArgs e) => Dispatcher.UIThread.Post(
        () =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        },
        DispatcherPriority.Input);

    private void OnTitleLostFocus(object? sender, RoutedEventArgs e)
    {
        if (TitleBox.ContextFlyout?.IsOpen != true)
        {
            CommitTitle();
        }
    }

    private void OnTitleKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitTitle();
            ClearFocus();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            ResetTitle();
            ClearFocus();
        }
    }

    private void ClearFocus() => TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);

    private void CommitTitle()
    {
        if (ViewModel is { IsScratchpad: false } viewModel && (TitleBox.Text ?? string.Empty) != viewModel.Title)
        {
            viewModel.Rename(TitleBox.Text ?? string.Empty);
            ResetTitle();
        }
    }

    // Typing changed what the box shows but not the title; this shows the title the note really has.
    private void ResetTitle() => TitleBox.SetCurrentValue(TextBox.TextProperty, ViewModel?.Title);
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Meerkat.Abstractions.Notes;
using Meerkat.Widgets.Notes.Storage;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Widgets.Notes.Views;

public partial class NotesWidgetView : UserControl
{
    public NotesWidgetView()
    {
        InitializeComponent();
        _expandTimer.Tick += OnExpandTimerTick;
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is NotesWidgetViewModel previous)
            {
                previous.TitleEditRequested -= OnTitleEditRequested;
            }

            if (e.NewValue is NotesWidgetViewModel current)
            {
                current.TitleEditRequested += OnTitleEditRequested;
                ListColumn.Width = new GridLength(current.ListWidth);
            }
        };
    }

    private NotesWidgetViewModel? ViewModel => DataContext as NotesWidgetViewModel;

    private bool _nextCaretAtStart;

    // Where the mouse went down on a row that can be moved, until it is released or the row is dragged away.
    private Point _dragStart;
    private NoteListItemViewModel? _dragCandidate;

    // The closed folder something is being held over, and the moment after which it opens.
    private readonly DispatcherTimer _expandTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private string? _expandingFolder;

    // Clicking a block does not move the keyboard focus, so the block being edited would stay open.
    // Any click outside of its text field therefore ends the editing first.
    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox { DataContext: BlockViewModel { IsEditing: true }, IsMouseOver: false })
        {
            ViewModel?.CommitEditing();
        }
    }

    private void OnBlockClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: BlockViewModel block })
        {
            ViewModel?.BeginEdit(block);
            e.Handled = true;
        }
    }

    private void OnAddBlockClicked(object sender, MouseButtonEventArgs e) => ViewModel?.AddBlockCommand.Execute(null);

    private void OnAddAreaKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            ViewModel?.AddBlockCommand.Execute(null);
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            AddArea.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
        }
    }

    // A block that has the keyboard focus without being edited: the arrow keys move on, Enter opens it.
    private void OnBlockKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource != sender || sender is not FrameworkElement { DataContext: BlockViewModel block } element)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter or Key.F2:
                ViewModel?.BeginEdit(block);
                break;
            case Key.Down:
                element.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                break;
            case Key.Up:
                element.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnEditorShown(object sender, RoutedEventArgs e) => FocusEditor(sender);

    private void OnEditorVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => FocusEditor(sender);

    private void FocusEditor(object sender)
    {
        if (sender is not TextBox { IsVisible: true, DataContext: BlockViewModel { IsEditing: true } } editor)
        {
            return;
        }

        // Coming from the block below, the caret belongs at the end; coming from above, at the start.
        var caretAtStart = _nextCaretAtStart;
        _nextCaretAtStart = false;

        // The field has only just become visible; it can take the focus once the layout has caught up.
        editor.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (editor.IsVisible && !editor.IsKeyboardFocused)
            {
                editor.Focus();
                editor.CaretIndex = caretAtStart ? 0 : editor.Text.Length;
                editor.BringIntoView();
            }
        });
    }

    private void OnEditorLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: BlockViewModel { IsEditing: true } })
        {
            ViewModel?.CommitEditing();
        }
    }

    private void OnEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox editor || ViewModel is not { } viewModel)
        {
            return;
        }

        var modifiers = Keyboard.Modifiers;
        var line = editor.GetLineIndexFromCharacterIndex(editor.CaretIndex);
        var hasSelection = editor.SelectionLength > 0;
        switch (e.Key)
        {
            case Key.Escape:
                // Handled here so that Escape ends the editing instead of closing the panel.
                var index = viewModel.Blocks.IndexOf((BlockViewModel)editor.DataContext);
                viewModel.CommitEditing();
                FocusBlock(index);
                break;
            case Key.Enter when modifiers == ModifierKeys.Control:
                viewModel.CommitAndInsertBelow();
                break;
            case Key.Tab when modifiers == ModifierKeys.None:
                _nextCaretAtStart = true;
                viewModel.EditAdjacent(1);
                break;
            case Key.Tab when modifiers == ModifierKeys.Shift:
                viewModel.EditAdjacent(-1);
                break;

            // The arrow keys leave the block only from its first and last line, like the edge of a page.
            case Key.Down when modifiers == ModifierKeys.None && !hasSelection && line == editor.LineCount - 1:
                _nextCaretAtStart = true;
                viewModel.EditAdjacent(1);
                break;
            case Key.Up when modifiers == ModifierKeys.None && !hasSelection && line <= 0:
                viewModel.EditAdjacent(-1);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Gives the keyboard focus to a block that is shown rendered, so the keyboard can carry on from there.</summary>
    private void FocusBlock(int index) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (ViewModel is not { } viewModel || viewModel.Blocks.Count == 0)
        {
            AddArea.Focus();
            return;
        }

        var container = BlockList.ItemContainerGenerator.ContainerFromIndex(Math.Clamp(index, 0, viewModel.Blocks.Count - 1));
        if (container is not null && VisualTreeHelper.GetChildrenCount(container) > 0 && VisualTreeHelper.GetChild(container, 0) is UIElement { IsVisible: true } block)
        {
            block.Focus();
        }
        else
        {
            AddArea.Focus();
        }
    });
    // What the menu of a row offers depends on the row, and the folders to move to on what is there right now.
    private void OnRowMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is FrameworkElement { ContextMenu: { } menu } row && FillMenu(row, menu))
        {
            menu.Placement = PlacementMode.MousePoint;
        }
        else
        {
            // The scratchpad stays where it is; unless a plugin added to its menu, there is nothing to offer.
            e.Handled = true;
        }
    }

    private void OnRowMoreClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Parent: FrameworkElement { ContextMenu: { } menu } row } button && FillMenu(row, menu))
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private bool FillMenu(FrameworkElement row, ContextMenu menu)
    {
        menu.Items.Clear();
        if (row.DataContext is not NoteListItemViewModel item || ViewModel is not { } viewModel)
        {
            return false;
        }

        // The scratchpad stays where it is, so its menu only holds what plugins added.
        var added = viewModel.GetMenuEntries(item);
        if (!item.CanMove)
        {
            AddEntries(menu, viewModel, added);
            return menu.Items.Count > 0;
        }

        if (item.IsFolder)
        {
            menu.Items.Add(CreateMenuItem("New note here", () => viewModel.NewNoteIn(item.Name), "Ctrl+N"));
            menu.Items.Add(CreateMenuItem("New subfolder", () => viewModel.NewFolderIn(item.Name)));
            menu.Items.Add(CreateMenuItem("Rename", () => viewModel.BeginRenameFolder(item.Name), "F2"));
            menu.Items.Add(CreateMenuItem("Open in Explorer", () => viewModel.OpenFolderExternally(item.Name)));
        }

        if (viewModel.GetMoveTargets(item) is { Count: > 0 } targets)
        {
            var move = CreateMenuItem("Move to", null);
            foreach (var target in targets)
            {
                move.Items.Add(CreateMenuItem(target.Title, () => viewModel.Move(item.Name, item.IsFolder, target.Folder)));
            }

            menu.Items.Add(move);
        }

        if (added.Count > 0)
        {
            // In a part of their own, so that it stays plain what is the widget's and what a plugin's.
            menu.Items.Add(new Separator { Style = (Style)FindResource("RowMenuSeparatorStyle") });
            AddEntries(menu, viewModel, added);
        }

        menu.Items.Add(new Separator { Style = (Style)FindResource("RowMenuSeparatorStyle") });
        menu.Items.Add(item.IsFolder
            ? CreateMenuItem("Delete …", () => viewModel.RequestDeleteFolder(item.Name), "Del", isDestructive: true)
            : CreateMenuItem("Move to the recycle bin", () => viewModel.Delete(item.Name), isDestructive: true));
        return true;
    }

    private void AddEntries(ContextMenu menu, NotesWidgetViewModel viewModel, IReadOnlyList<NoteMenuEntry> entries)
    {
        foreach (var entry in entries)
        {
            var item = CreateMenuItem(entry.Label, () => _ = viewModel.RunMenuEntryAsync(entry));
            item.ToolTip = $"From the plugin {entry.Owner}";
            menu.Items.Add(item);
        }
    }

    private MenuItem CreateMenuItem(string header, Action? run, string? gesture = null, bool isDestructive = false)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture ?? string.Empty, Style = (Style)FindResource("RowMenuItemStyle") };
        if (isDestructive)
        {
            // What takes something away is told apart from the rest before it is clicked.
            item.SetResourceReference(ForegroundProperty, "Overlay.Danger");
        }

        if (run is not null)
        {
            item.Click += (_, _) => run();
        }

        return item;
    }

    private void OnListResized(object sender, DragCompletedEventArgs e) => ViewModel?.SaveListWidth(ListColumn.ActualWidth);

    private void OnListWidthReset(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ViewModel?.SaveListWidth(null);
        ListColumn.Width = new GridLength(NotesWidgetViewModel.DefaultListWidth);
    }

    // The keys the menu of a folder names, while its row has the keyboard focus. A note has none: it would
    // be gone at a slip of a finger, where a folder asks first.
    private void OnRowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox || sender is not FrameworkElement { DataContext: NoteListItemViewModel { IsFolder: true } item } || ViewModel is not { } viewModel)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.F2:
                viewModel.BeginRenameFolder(item.Name);
                break;
            case Key.Delete:
                viewModel.RequestDeleteFolder(item.Name);
                break;
            case Key.N when Keyboard.Modifiers == ModifierKeys.Control:
                viewModel.NewNoteIn(item.Name);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // Handled here so that Escape answers the question instead of closing the panel.
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && ViewModel is { HasPendingDeletion: true } viewModel)
        {
            e.Handled = true;
            viewModel.CancelDeletionCommand.Execute(null);
        }
    }

    // Enter and Space go to the button that has the focus, and that is the one that deletes nothing.
    private void OnCancelDeletionShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Button { IsVisible: true } button)
        {
            button.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => button.Focus());
        }
    }

    private void OnRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragCandidate = sender is FrameworkElement { DataContext: NoteListItemViewModel { CanMove: true, IsRenaming: false } item } ? item : null;
        _dragStart = e.GetPosition(this);
    }

    // A row that is dragged far enough to tell it from a click is carried along, to be dropped on a folder.
    private void OnRowMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragCandidate is not { } item || e.LeftButton != MouseButtonState.Pressed)
        {
            _dragCandidate = null;
            return;
        }

        var moved = e.GetPosition(this) - _dragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragCandidate = null;

        // The button of the row holds the mouse since it was pressed; let go of, it does not take the drag for a click.
        Mouse.Capture(null);
        DragChipText.Text = item.Title;
        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(NoteListItemViewModel), item), DragDropEffects.Move);
        }
        finally
        {
            DragChip.Visibility = Visibility.Collapsed;
            StopExpanding();
        }
    }

    // Wherever on the page the pointer is, what is dragged stays next to it.
    private void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        if (GetDragged(e) is null)
        {
            return;
        }

        var position = e.GetPosition(this);
        Canvas.SetLeft(DragChip, position.X + 14);
        Canvas.SetTop(DragChip, position.Y + 12);
        DragChip.Visibility = Visibility.Visible;
    }

    // Reached only where neither a row nor the list took the drag: nothing can be dropped there.
    private void OnDragOverElsewhere(object sender, DragEventArgs e)
    {
        if (GetDragged(e) is not null)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }
    }

    private void OnRowDragOver(object sender, DragEventArgs e)
    {
        var row = (FrameworkElement)sender;
        var canDrop = GetDropFolder(row, e) is not null;
        e.Effects = canDrop ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;

        var item = row.DataContext as NoteListItemViewModel;
        if (item is { IsFolder: true })
        {
            // A folder is marked as a whole: what is dropped on it goes into it.
            row.Tag = canDrop ? "Drop" : null;
        }
        else
        {
            // A note is not a place to drop into; the line next to it says that the row is sorted in there.
            row.Tag = !canDrop ? null : e.GetPosition(row).Y < row.ActualHeight / 2 && item is { IsScratchpad: false } ? "Above" : "Below";
        }

        // Held over a closed folder for a moment, the folder opens, so that a folder in it can be reached.
        if (item is { IsFolder: true, IsExpanded: false } && GetDragged(e) is { } dragged && !(dragged.IsFolder && NotePath.IsWithin(item.Name, dragged.Name)))
        {
            if (!string.Equals(_expandingFolder, item.Name, StringComparison.OrdinalIgnoreCase))
            {
                StopExpanding();
                _expandingFolder = item.Name;
                _expandTimer.Start();
            }
        }
        else
        {
            StopExpanding();
        }
    }

    private void OnRowDragLeave(object sender, DragEventArgs e)
    {
        ((FrameworkElement)sender).Tag = null;
        StopExpanding();
    }

    private void OnRowDrop(object sender, DragEventArgs e)
    {
        var row = (FrameworkElement)sender;
        row.Tag = null;
        e.Handled = true;
        StopExpanding();
        if (GetDropFolder(row, e) is { } folder && GetDragged(e) is { } dragged)
        {
            ViewModel?.Move(dragged.Name, dragged.IsFolder, folder);
        }
    }

    private void OnListDragOver(object sender, DragEventArgs e)
    {
        e.Effects = CanDropInto(GetDragged(e), NotePath.Root) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnListDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (GetDragged(e) is { } dragged && CanDropInto(dragged, NotePath.Root))
        {
            ViewModel?.Move(dragged.Name, dragged.IsFolder, NotePath.Root);
        }
    }

    private void OnExpandTimerTick(object? sender, EventArgs e)
    {
        var folder = _expandingFolder;
        StopExpanding();
        if (folder is not null)
        {
            ViewModel?.ExpandFolder(folder);
        }
    }

    private void StopExpanding()
    {
        _expandTimer.Stop();
        _expandingFolder = null;
    }

    /// <summary>The folder a drop on a row leads to: the folder itself, or the one a note is in. Null if what is dragged cannot go there.</summary>
    private static string? GetDropFolder(FrameworkElement row, DragEventArgs e)
    {
        if (row.DataContext is not NoteListItemViewModel target)
        {
            return null;
        }

        var folder = target.IsFolder ? target.Name : target.IsScratchpad ? NotePath.Root : NotePath.Folder(target.Name);
        return CanDropInto(GetDragged(e), folder) ? folder : null;
    }

    private static NoteListItemViewModel? GetDragged(DragEventArgs e) => e.Data.GetData(typeof(NoteListItemViewModel)) as NoteListItemViewModel;

    // Not where it is already, and a folder neither into itself nor into what it holds.
    private static bool CanDropInto(NoteListItemViewModel? dragged, string folder) =>
        dragged is not null
        && !string.Equals(NotePath.Folder(dragged.Name), folder, StringComparison.OrdinalIgnoreCase)
        && !(dragged.IsFolder && NotePath.IsWithin(folder, dragged.Name));

    private void OnFolderNameShown(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { IsVisible: true } box)
        {
            return;
        }

        // The field has only just become visible; it can take the focus once the layout has caught up.
        box.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (box.IsVisible)
            {
                box.Focus();
                box.SelectAll();
                box.BringIntoView();
            }
        });
    }

    private void OnFolderNameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndFolderName(sender, keep: true);

    private void OnFolderNameKeyDown(object sender, KeyEventArgs e)
    {
        // Handled here so that Escape discards the name instead of closing the panel.
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            EndFolderName(sender, keep: e.Key == Key.Enter);
        }
    }

    // Ending the typing rebuilds the list, which takes the focus from the field once more; the widget
    // ignores that second call, as the folder is no longer being renamed by then.
    private void EndFolderName(object sender, bool keep)
    {
        if (sender is TextBox { DataContext: NoteListItemViewModel { IsRenaming: true } item } box)
        {
            ViewModel?.RenameFolder(item.Name, keep ? box.Text : null);
        }
    }

    private void OnTitleEditRequested(object? sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        TitleBox.Focus();
        TitleBox.SelectAll();
    });

    private void OnTitleLostFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitTitle();

    private void OnTitleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitTitle();
            Keyboard.ClearFocus();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            ResetTitle();
            Keyboard.ClearFocus();
        }
    }

    private void CommitTitle()
    {
        if (ViewModel is { IsScratchpad: false } viewModel && TitleBox.Text != viewModel.Title)
        {
            viewModel.Rename(TitleBox.Text);
            ResetTitle();
        }
    }

    // Typing replaced the one-way binding's value locally; this shows the title the note really has.
    private void ResetTitle() => TitleBox.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
}

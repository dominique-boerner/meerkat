using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meerkat.Abstractions.Notes;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Storage;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Widgets.Notes.Views;

public partial class NotesWidgetView : UserControl
{
    // How far the pointer has to go with the button held down to tell dragging from a click.
    private const double DragDistance = 4;

    // The Control key as the keyboard names it, ready for the key to follow: a Mac prints a sign on it.
    private static readonly string ControlKey = OperatingSystem.IsMacOS() ? "⌃" : "Ctrl+";

    // The rows are dragged within the page only.
    private static readonly DataFormat<NoteListItemViewModel> RowFormat = DataFormat.CreateInProcessFormat<NoteListItemViewModel>("meerkat.note-row");

    // Where the pointer went down on a row that can be moved, until it is released or the row is dragged away.
    private PointerPressedEventArgs? _dragPress;
    private Point _dragStart;
    private NoteListItemViewModel? _dragCandidate;

    // The row marked as the place of a drop, and the closed folder something is being held over.
    private Grid? _markedRow;
    private readonly DispatcherTimer _expandTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private string? _expandingFolder;

    private NotesWidgetViewModel? _subscribed;
    private WindowBase? _window;
    private bool _nextCaretAtStart;

    // The text field a link is being typed in while notes are on offer for it, and where its brackets open.
    private TextBox? _linkEditor;
    private int _linkStart;

    /// <summary>The keys that work while a block is edited, for the line below the note.</summary>
    public static string EditingKeys { get; } = $"{ControlKey}Enter new block · Tab next, in a list one level in · Esc done";

    public NotesWidgetView()
    {
        InitializeComponent();

        // Both have to come before the controls themselves react, as the preview events of Windows do.
        AddHandler(PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);

        // The button of a row keeps these to itself.
        AddHandler(PointerMovedEvent, OnDragPointerMoved, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, _) => _dragCandidate = null, handledEventsToo: true);

        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
        _expandTimer.Tick += OnExpandTimerTick;

        // A line knows that it has a link, the page where it leads.
        AddHandler(MarkdownTextBlock.LinkActivatedEvent, (_, e) => e.Handled = ViewModel?.Follow(e.Link) ?? false);
        AddHandler(TextBox.PastingFromClipboardEvent, OnEditorPasting);

        // Enter and Space go to the button that has the focus, and that is the one that deletes nothing.
        Question.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && Question.IsVisible)
            {
                Dispatcher.UIThread.Post(() => CancelButton.Focus(NavigationMethod.Directional), DispatcherPriority.Input);
            }
        };
    }

    private NotesWidgetViewModel? ViewModel => DataContext as NotesWidgetViewModel;

    /// <summary>Done once what was pasted last is in its field. Tests wait for it.</summary>
    public Task Pasted { get; private set; } = Task.CompletedTask;

    // An address pasted over words makes them a link to it. The field is told that the pasting is
    // done here, as what is pasted is only known once the clipboard answered.
    private void OnEditorPasting(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TextBox { DataContext: BlockViewModel { IsEditing: true } } editor
            && editor.SelectionStart != editor.SelectionEnd
            && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            e.Handled = true;
            Pasted = PasteOverAsync(editor, clipboard);
        }
    }

    private static async Task PasteOverAsync(TextBox editor, IClipboard clipboard)
    {
        string? pasted;
        try
        {
            pasted = await clipboard.TryGetTextAsync();
        }
        catch (Exception)
        {
            // Another program may hold the clipboard; nothing is pasted then, as with an empty one.
            return;
        }

        if (pasted is { Length: > 0 } && editor.DataContext is BlockViewModel { IsEditing: true })
        {
            editor.SelectedText = NoteLink.PasteOver(editor.SelectedText, pasted);
        }
    }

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
            ListColumn.Width = new GridLength(_subscribed.ListWidth);
        }
    }

    private ColumnDefinition ListColumn => Layout.ColumnDefinitions[0];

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
        else if (focused is TextBox box && box.Classes.Contains("folderName"))
        {
            EndFolderName(box, keep: true);
        }
    }

    // Clicking a block does not necessarily move the keyboard focus, so the block being edited would stay open.
    // Any click outside of its text field therefore ends the editing first.
    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // What opens above the page, such as the menu of the text field, belongs to no place on it.
        // A click on a note that is on offer for a link belongs to the text field the link is typed in.
        if (e.Source is Visual source
            && this.IsVisualAncestorOf(source)
            && !LinkPickerBox.IsVisualAncestorOf(source)
            && source.FindAncestorOfType<TextBox>(includeSelf: true) is not { DataContext: BlockViewModel { IsEditing: true } })
        {
            // Nothing happens if no block is being edited.
            ViewModel?.CommitEditing();
        }

        _dragCandidate = null;
        if (e.Source is Visual pressed
            && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            && pressed.FindAncestorOfType<Button>(includeSelf: true) is { DataContext: NoteListItemViewModel { CanMove: true, IsRenaming: false } item } button
            && button.Classes.Contains("note"))
        {
            _dragCandidate = item;
            _dragPress = e;
            _dragStart = e.GetPosition(this);
        }
    }

    // The keys of the text fields and of the rows are looked at before they use them.
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && ViewModel is { HasPendingDeletion: true } asking)
        {
            // Handled here so that Escape answers the question instead of closing the panel.
            e.Handled = true;
            asking.CancelDeletionCommand.Execute(null);
        }
        else if (e.Source is TextBox name && name.Classes.Contains("folderName"))
        {
            // Handled here so that Escape discards the name instead of closing the panel.
            if (e.Key is Key.Enter or Key.Escape)
            {
                e.Handled = true;
                EndFolderName(name, keep: e.Key == Key.Enter);
            }
        }
        else if (e.Source is Button { DataContext: NoteListItemViewModel { IsFolder: true } folder })
        {
            OnFolderKeyDown(folder, e);
        }
        else if (e.Source == TitleBox)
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
        // The scratchpad has no title to edit; there it is the last row of the list.
        List<Control?> before = [TitleBox.IsVisible ? TitleBox : NoteList.GetVisualDescendants().OfType<Button>().LastOrDefault(button => button.Classes.Contains("note"))];
        List<Control> stops =
        [
            .. before.OfType<Control>(),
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
            if (sender == _linkEditor)
            {
                CloseLinkPicker();
            }
        }
        else if (sender is TextBox editor
            && (e.Property == TextBox.TextProperty || (e.Property == TextBox.CaretIndexProperty && editor == _linkEditor)))
        {
            // Typing opens the notes on offer; moving the caret only closes them, when it leaves the link.
            var typed = e.Property == TextBox.TextProperty;
            Dispatcher.UIThread.Post(() => UpdateLinkPicker(editor, mayOpen: typed));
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


    // Looked at once the field has both its new text and its new caret: a link may be typed there.
    private void UpdateLinkPicker(TextBox editor, bool mayOpen)
    {
        if (ViewModel is not { } viewModel
            || !editor.IsFocused
            || editor.DataContext is not BlockViewModel { IsEditing: true }
            || editor.SelectionStart != editor.SelectionEnd
            || LinkPicker.QueryAt(editor.Text ?? string.Empty, editor.CaretIndex) is not { } typing
            || (!mayOpen && (_linkEditor != editor || typing.Start != _linkStart))
            || viewModel.SuggestLinks(typing.Query) is not { Count: > 0 } found)
        {
            if (_linkEditor == editor || _linkEditor is null)
            {
                CloseLinkPicker();
            }

            return;
        }

        _linkEditor = editor;
        _linkStart = typing.Start;
        LinkList.ItemsSource = found;
        LinkList.SelectedIndex = 0;
        LinkPickerBox.IsVisible = true;

        // Below the caret, or above it where the page ends too soon; never over the edge of the page.
        var presenter = editor.FindDescendantOfType<TextPresenter>();
        var caret = presenter?.TextLayout.HitTestTextPosition(editor.CaretIndex) ?? default;
        var below = ((Visual?)presenter ?? editor).TranslatePoint(new Point(caret.Left, caret.Bottom), LinkLayer) ?? default;
        LinkPickerBox.Measure(Size.Infinity);
        var size = LinkPickerBox.DesiredSize;
        var top = below.Y + 4;
        if (top + size.Height > LinkLayer.Bounds.Height - 4)
        {
            top = Math.Max(4, below.Y - caret.Height - size.Height - 4);
        }

        Canvas.SetLeft(LinkPickerBox, Math.Clamp(below.X, 4, Math.Max(4, LinkLayer.Bounds.Width - size.Width - 4)));
        Canvas.SetTop(LinkPickerBox, top);
    }

    private void CloseLinkPicker()
    {
        _linkEditor = null;
        LinkPickerBox.IsVisible = false;
        LinkList.ItemsSource = null;
    }

    /// <summary>The keys that go to the notes on offer while they are shown; false for every other key.</summary>
    private bool OnLinkPickerKey(TextBox editor, KeyEventArgs e)
    {
        var count = LinkList.ItemCount;
        switch (e.Key)
        {
            case Key.Down when e.KeyModifiers == KeyModifiers.None:
                LinkList.SelectedIndex = (LinkList.SelectedIndex + 1) % count;
                break;
            case Key.Up when e.KeyModifiers == KeyModifiers.None:
                LinkList.SelectedIndex = (LinkList.SelectedIndex + count - 1) % count;
                break;
            case Key.Enter or Key.Tab when e.KeyModifiers == KeyModifiers.None && LinkList.SelectedItem is LinkSuggestion chosen:
                InsertLink(editor, chosen);
                break;
            case Key.Escape:
                // Closes the notes on offer only; the next Escape ends the editing.
                CloseLinkPicker();
                break;
            default:
                return false;
        }

        return true;
    }

    private void OnLinkPicked(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left
            && _linkEditor is { } editor
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: LinkSuggestion chosen })
        {
            e.Handled = true;
            InsertLink(editor, chosen);
        }
    }

    private void InsertLink(TextBox editor, LinkSuggestion chosen)
    {
        var start = _linkStart;
        CloseLinkPicker();
        if (ViewModel?.ChooseLink(chosen) is not { } target)
        {
            return;
        }

        var (text, caret) = LinkPicker.Insert(editor.Text ?? string.Empty, start, editor.CaretIndex, target);
        editor.Text = text;
        editor.SelectionStart = editor.SelectionEnd = editor.CaretIndex = caret;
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

        // While notes are on offer for a link, the keys that choose one go there.
        if (_linkEditor == editor && OnLinkPickerKey(editor, e))
        {
            e.Handled = true;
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
            // In a list, Tab moves the item one level in and Shift+Tab one out. Where there is nothing to
            // move, as in plain text or for an item that is as far in or out as it can be, they go on to
            // the next and the previous block.
            case Key.Tab when modifiers == KeyModifiers.None:
                if (!ShiftListItems(editor, outwards: false))
                {
                    _nextCaretAtStart = true;
                    viewModel.EditAdjacent(1);
                }

                break;
            case Key.Tab when modifiers == KeyModifiers.Shift:
                if (!ShiftListItems(editor, outwards: true))
                {
                    viewModel.EditAdjacent(-1);
                }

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

    /// <summary>Moves the list items the selection of the field touches one level in or out; false if none could be moved.</summary>
    private static bool ShiftListItems(TextBox editor, bool outwards)
    {
        if (ListLevels.Shift(editor.Text ?? string.Empty, editor.SelectionStart, editor.SelectionEnd, outwards) is not { } shifted)
        {
            return false;
        }

        // The selection may have been drawn from its end to its start, which it keeps.
        var isBackwards = editor.SelectionStart > editor.SelectionEnd;
        editor.Text = shifted.Text;
        editor.SelectionStart = isBackwards ? shifted.SelectionEnd : shifted.SelectionStart;
        editor.SelectionEnd = isBackwards ? shifted.SelectionStart : shifted.SelectionEnd;
        return true;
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

    // The keys the menu of a folder names, while its row has the keyboard focus. A note has none: it would
    // be gone at a slip of a finger, where a folder asks first.
    private void OnFolderKeyDown(NoteListItemViewModel folder, KeyEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.F2:
                viewModel.BeginRenameFolder(folder.Name);
                break;
            case Key.Delete:
                viewModel.RequestDeleteFolder(folder.Name);
                break;
            case Key.N when e.KeyModifiers == KeyModifiers.Control:
                viewModel.NewNoteIn(folder.Name);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // Runs before the menu of the row opens; without anything to offer, there is no empty box.
    private void OnRowMenuRequested(object? sender, ContextRequestedEventArgs e) =>
        e.Handled = sender is not Grid { ContextMenu: { } menu } row || !FillMenu(row, menu);

    private void OnRowMoreClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Parent: Grid { ContextMenu: { } menu } row } button || !FillMenu(row, menu))
        {
            return;
        }

        e.Handled = true;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.BottomEdgeAlignedRight;
        menu.Closed += Restore;
        menu.Open(row);

        // The next right click opens it at the pointer again.
        void Restore(object? closed, RoutedEventArgs args)
        {
            menu.Closed -= Restore;
            menu.PlacementTarget = null;
            menu.Placement = PlacementMode.Pointer;
        }
    }

    // What the menu of a row offers depends on the row, and the folders to move to on what is there right now.
    private bool FillMenu(Control row, ContextMenu menu)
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
            menu.Items.Add(CreateMenuItem("New note here", () => viewModel.NewNoteIn(item.Name), $"{ControlKey}N"));
            menu.Items.Add(CreateMenuItem("New subfolder", () => viewModel.NewFolderIn(item.Name)));
            menu.Items.Add(CreateMenuItem("Rename", () => viewModel.BeginRenameFolder(item.Name), "F2"));
            menu.Items.Add(CreateMenuItem("Open in file manager", () => viewModel.OpenFolderExternally(item.Name)));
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
            menu.Items.Add(new Separator { Margin = new Thickness(6, 4) });
            AddEntries(menu, viewModel, added);
        }

        menu.Items.Add(new Separator { Margin = new Thickness(6, 4) });
        menu.Items.Add(item.IsFolder
            ? CreateMenuItem("Delete …", () => viewModel.RequestDeleteFolder(item.Name), "Del", isDestructive: true)
            : CreateMenuItem("Move to the trash", () => viewModel.Delete(item.Name), isDestructive: true));
        return true;
    }

    private void AddEntries(ContextMenu menu, NotesWidgetViewModel viewModel, IReadOnlyList<NoteMenuEntry> entries)
    {
        foreach (var entry in entries)
        {
            var item = CreateMenuItem(entry.Label, () => _ = viewModel.RunMenuEntryAsync(entry));
            ToolTip.SetTip(item, $"From the plugin {entry.Owner}");
            menu.Items.Add(item);
        }
    }

    private MenuItem CreateMenuItem(string header, Action? run, string? gesture = null, bool isDestructive = false)
    {
        // A text is shown as it is: an underscore in the name of a folder is not an access key.
        var item = new MenuItem { Header = header, Tag = gesture };
        if (this.TryFindResource("RowMenuEntry", out var theme))
        {
            item.Theme = theme as ControlTheme;
        }

        if (isDestructive)
        {
            // What takes something away is told apart from the rest before it is clicked.
            item.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Overlay.Danger"));
        }

        if (run is not null)
        {
            // After the menu has closed, so that a field it asks for can take the focus.
            item.Click += (_, _) => Dispatcher.UIThread.Post(run, DispatcherPriority.Input);
        }

        return item;
    }

    private void OnListResized(object? sender, VectorEventArgs e) => ViewModel?.SaveListWidth(ListColumn.ActualWidth);

    private void OnListWidthReset(object? sender, TappedEventArgs e)
    {
        e.Handled = true;
        ViewModel?.SaveListWidth(null);
        ListColumn.Width = new GridLength(NotesWidgetViewModel.DefaultListWidth);
    }

    // A row that is dragged far enough to tell it from a click is carried along, to be dropped on a folder.
    private async void OnDragPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is not { } item || _dragPress is not { } press)
        {
            return;
        }

        var moved = e.GetPosition(this) - _dragStart;
        if (Math.Abs(moved.X) < DragDistance && Math.Abs(moved.Y) < DragDistance)
        {
            return;
        }

        _dragCandidate = null;

        // The button of the row holds the pointer since it was pressed; let go of, it does not take the drag for a click.
        e.Pointer.Capture(null);
        DragChipText.Text = item.Title;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(RowFormat, item));
        try
        {
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Move);
        }
        finally
        {
            DragChip.IsVisible = false;
            Mark(null, null);
            StopExpanding();
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (GetDragged(e) is not { } dragged)
        {
            return;
        }

        // Wherever on the page the pointer is, what is dragged stays next to it.
        var position = e.GetPosition(this);
        Canvas.SetLeft(DragChip, position.X + 14);
        Canvas.SetTop(DragChip, position.Y + 12);
        DragChip.IsVisible = true;

        e.Handled = true;
        if (RowAt(e) is not ({ DataContext: NoteListItemViewModel item } row))
        {
            Mark(null, null);
            StopExpanding();
            e.DragEffects = IsOverList(e) && CanDropInto(dragged, NotePath.Root) ? DragDropEffects.Move : DragDropEffects.None;
            return;
        }

        var canDrop = CanDropInto(dragged, FolderOf(item));
        e.DragEffects = canDrop ? DragDropEffects.Move : DragDropEffects.None;

        // A folder is marked as a whole: what is dropped on it goes into it. A note is not a place to drop
        // into; the line next to it says that the row is sorted in there.
        var mark = !canDrop ? null
            : item.IsFolder ? "drop"
            : !item.IsScratchpad && e.GetPosition(row).Y < row.Bounds.Height / 2 ? "above" : "below";
        Mark(row, mark);

        // Held over a closed folder for a moment, the folder opens, so that a folder in it can be reached.
        if (item is { IsFolder: true, IsExpanded: false } && !(dragged.IsFolder && NotePath.IsWithin(item.Name, dragged.Name)))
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

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        Mark(null, null);
        StopExpanding();
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (GetDragged(e) is not { } dragged)
        {
            return;
        }

        e.Handled = true;
        Mark(null, null);
        StopExpanding();
        var folder = RowAt(e) is { DataContext: NoteListItemViewModel item } ? FolderOf(item) : IsOverList(e) ? NotePath.Root : null;
        if (folder is not null && CanDropInto(dragged, folder))
        {
            ViewModel?.Move(dragged.Name, dragged.IsFolder, folder);
        }
    }

    private static Grid? RowAt(DragEventArgs e) =>
        (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Grid>().FirstOrDefault(grid => grid.Classes.Contains("row"));

    private bool IsOverList(DragEventArgs e) => e.Source is Visual source && (source == ListSide || ListSide.IsVisualAncestorOf(source));

    private void Mark(Grid? row, string? mark)
    {
        if (_markedRow is not null && _markedRow != row)
        {
            _markedRow.Classes.RemoveAll(["drop", "above", "below"]);
        }

        _markedRow = row;
        foreach (var name in (string[])["drop", "above", "below"])
        {
            row?.Classes.Set(name, name == mark);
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

    private static NoteListItemViewModel? GetDragged(DragEventArgs e) => e.DataTransfer.TryGetValue(RowFormat);

    /// <summary>The folder a drop on a row leads to: the folder itself, or the one a note is in.</summary>
    private static string FolderOf(NoteListItemViewModel target) =>
        target.IsFolder ? target.Name : target.IsScratchpad ? NotePath.Root : NotePath.Folder(target.Name);

    // Not where it is already, and a folder neither into itself nor into what it holds.
    private static bool CanDropInto(NoteListItemViewModel dragged, string folder) =>
        !string.Equals(NotePath.Folder(dragged.Name), folder, StringComparison.OrdinalIgnoreCase)
        && !(dragged.IsFolder && NotePath.IsWithin(folder, dragged.Name));

    private void OnFolderNameShown(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: NoteListItemViewModel { IsRenaming: true } } box)
        {
            return;
        }

        // The field has only just become visible; it can take the focus once the layout has caught up.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (box.IsEffectivelyVisible)
                {
                    box.Focus();
                    box.SelectAll();
                    box.BringIntoView();
                }
            },
            DispatcherPriority.Input);
    }

    private void OnFolderNameLostFocus(object? sender, RoutedEventArgs e)
    {
        // The menu of the field takes the focus while it is open; the typing goes on behind it.
        if (sender is TextBox { ContextFlyout: not { IsOpen: true } } box)
        {
            EndFolderName(box, keep: true);
        }
    }

    // Ending the typing rebuilds the list, which may take the focus from the field once more; the widget
    // ignores that second call, as the folder is no longer being renamed by then.
    private void EndFolderName(TextBox box, bool keep)
    {
        if (box.DataContext is NoteListItemViewModel { IsRenaming: true } item)
        {
            ViewModel?.RenameFolder(item.Name, keep ? box.Text ?? string.Empty : null);
        }
    }

    // Typing changed what the box shows but not the title; this shows the title the note really has.
    private void ResetTitle() => TitleBox.SetCurrentValue(TextBox.TextProperty, ViewModel?.Title);
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Meerkat.Tests.Notes;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;
using static Meerkat.Views.Tests.Headless;

namespace Meerkat.Views.Tests.Notes;

public sealed class NotesWidgetViewTests
{
    private const string Note = "# Heading\n\nfirst block\n\nline one\nline two\n\nlast block\n";

    [Fact]
    public Task ClickingABlock_OpensItWithTheCaretAtTheEnd() => Run(() =>
    {
        var page = new Page();

        page.Window.Click(page.Block(1));

        var editor = page.Editor;
        Assert.Equal("first block", editor.Text);
        Assert.Same(editor, page.Window.Focused());
        Assert.Equal(editor.Text!.Length, editor.CaretIndex);
    });

    [Fact]
    public Task ClickingAnotherBlock_SavesTheOneBeingEdited() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));
        page.Window.Type(" changed");

        page.Window.Click(page.Block(3));

        Assert.Contains("first block changed", page.Saved);
        Assert.Equal("last block", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());
    });

    [Fact]
    public Task ClickingOutsideOfTheTextField_EndsTheEditing() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));
        page.Window.Type("!");

        // The title of the footer takes no focus.
        page.Window.Click(page.View.Visible<TextBlock>().Single(text => text.Text?.StartsWith("Ctrl+Enter", StringComparison.Ordinal) == true));

        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
        Assert.Contains("first block!", page.Saved);
    });

    [Fact]
    public Task MovingTheFocusElsewhere_Saves() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));
        page.Window.Type("!");

        page.Search.Focus();
        Settle();

        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
        Assert.Contains("first block!", page.Saved);
    });

    [Fact]
    public Task LeavingTheWindow_Saves() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));
        page.Window.Type("!");

        Deactivate(page.Window);

        Assert.Contains("first block!", page.Saved);
    });

    [Fact]
    public Task LeavingThePage_Saves() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));
        page.Window.Type("!");

        page.Window.Content = null;
        Settle();

        Assert.Contains("first block!", page.Saved);
    });

    [Fact]
    public Task TheMenuOfTheTextField_DoesNotEndTheEditing() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));
        var editor = page.Editor;
        editor.SelectAll();
        var menu = (MenuFlyout)editor.ContextFlyout!;

        menu.ShowAt(editor);
        Settle();
        Assert.True(menu.IsOpen);
        Assert.Contains(page.Model.Blocks, block => block.IsEditing);

        // Choosing an entry works on the field that is still there.
        var cut = page.Window.Visible<MenuItem>().Single(item => Equals(item.Header, "Cut"));
        page.Window.Click(cut);

        Assert.False(menu.IsOpen);
        Assert.Contains(page.Model.Blocks, block => block.IsEditing);
        Assert.Equal(string.Empty, editor.Text ?? string.Empty);
        Assert.Same(editor, page.Window.Focused());
    });

    [Fact]
    public Task ClosingTheMenu_LeavesTheFieldInUse() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));
        var editor = page.Editor;
        editor.ContextFlyout!.ShowAt(editor);
        Settle();

        editor.ContextFlyout.Hide();
        Settle();

        Assert.Same(editor, page.Window.Focused());
        page.Search.Focus();
        Settle();
        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
    });

    [Fact]
    public Task ACheckBoxOfAnotherBlock_SavesAndTicks() => Run(() =>
    {
        // The box is above the edited block, so it stays under the pointer when that block closes.
        var page = new Page("- [ ] a task\n\nsome text\n");
        page.Window.Click(page.Block(1));
        page.Window.Type("!");

        page.Window.Click(page.View.Visible<CheckBox>().Single());

        Assert.Equal("- [x] a task\n\nsome text!\n", page.Saved);
        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
    });

    [Fact]
    public Task TheEditing_GoesOnAtTheEndsOfTheNote() => Run(() =>
    {
        var page = new Page("only block\n");
        page.Window.Click(page.Block(0));

        // Nothing is above the first block.
        page.Window.Press(Key.Up);
        Assert.Equal("only block", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());

        // Past the last block a new one is started.
        page.Window.Press(Key.Down);
        Assert.Equal(2, page.Model.Blocks.Count);
        Assert.Equal(string.Empty, page.Editor.Text ?? string.Empty);
        Assert.Same(page.Editor, page.Window.Focused());
        page.Window.Type("second");
        page.Window.Press(Key.Escape);
        Assert.Equal("only block\n\nsecond\n", page.Saved);
    });

    [Fact]
    public Task TheArrows_SkipTheDateLineThatIsNotShown() => Run(() =>
    {
        var page = new Page();
        page.Store.Write("scratchpad", "## Quick notes\n\n### 2026-11-27\n\n- 09:00 hello\n");
        page.Model.Open("scratchpad");
        Settle();
        page.Block(0).Focus();

        page.Window.Press(Key.Down);
        Assert.Same(page.Block(2), page.Window.Focused());
        page.Window.Press(Key.Up);
        Assert.Same(page.Block(0), page.Window.Focused());

        // Above the first block of the scratchpad, which has no title to edit, comes the last row of the list.
        page.Window.Press(Key.Up);
        Assert.Same(page.View.Visible<Button>().Last(button => button.Classes.Contains("note")), page.Window.Focused());
    });

    [Fact]
    public Task Escape_SavesAndKeepsTheKeyboardOnTheBlock() => Run(() =>
    {
        var page = new Page();
        var reached = 0;
        page.Window.KeyDown += (_, e) => reached += e.Key == Key.Escape ? 1 : 0;
        page.Window.Click(page.Block(1));
        page.Window.Type("!");

        page.Window.Press(Key.Escape);

        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
        Assert.Contains("first block!", page.Saved);
        Assert.Same(page.Block(1), page.Window.Focused());

        // The panel must not close because of it.
        Assert.Equal(0, reached);
    });

    [Fact]
    public Task AFocusedBlock_IsLeftWithTheArrowsAndOpenedWithEnterOrF2() => Run(() =>
    {
        var page = new Page();
        page.Block(1).Focus();

        page.Window.Press(Key.Down);
        Assert.Same(page.Block(2), page.Window.Focused());
        page.Window.Press(Key.Up);
        Assert.Same(page.Block(1), page.Window.Focused());
        page.Window.Press(Key.Enter);
        Assert.Equal("first block", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());

        page.Window.Press(Key.Escape);
        page.Window.Press(Key.F2);
        Assert.Equal("first block", page.Editor.Text);
    });

    [Fact]
    public Task CtrlEnter_ContinuesInANewBlockBelow() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));

        page.Window.Press(Key.Enter, RawInputModifiers.Control);
        page.Window.Type("between");
        page.Window.Press(Key.Escape);

        Assert.Contains("first block\n\nbetween\n\nline one", page.Saved);
    });

    [Fact]
    public Task ANestedList_ShowsEveryLevelFurtherIn() => Run(() =>
    {
        var page = new Page("- one\n  - [ ] two\n    - three\n- four\n");

        var lines = page.View.All<Grid>().Where(grid => grid.Classes.Contains("line")).ToList();
        var starts = lines.Select(line => line.Children.OfType<MarkdownTextBlock>().Single().TranslatePoint(default, page.View)!.Value.X).ToList();

        Assert.Equal(4, lines.Count);
        Assert.True(starts[0] < starts[1] && starts[1] < starts[2], string.Join(", ", starts));
        Assert.Equal(starts[0], starts[3]);
    });

    [Fact]
    public Task TabInAList_MovesTheItemOneLevelIn_AndShiftTabOut() => Run(() =>
    {
        var page = new Page("- one\n- two\n\nlast block\n");
        page.Window.Click(page.Block(0));

        page.Window.Press(Key.Tab);

        Assert.Equal("- one\n  - two", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());
        Assert.Equal(page.Editor.Text!.Length, page.Editor.CaretIndex);

        // It is one level below the item above it, which is as far as it goes: Tab moves on.
        page.Window.Press(Key.Tab);
        Assert.Equal("last block", page.Editor.Text);
        Assert.Contains("- one\n  - two", page.Saved);

        page.Window.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.Equal("- one\n  - two", page.Editor.Text);
        page.Window.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.Equal("- one\n- two", page.Editor.Text);
    });

    [Fact]
    public Task Tab_GoesToTheNextBlockAndShiftTabBack() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(1));

        page.Window.Press(Key.Tab);
        Assert.Equal("line one\nline two", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());
        Assert.Equal(0, page.Editor.CaretIndex);

        page.Window.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.Equal("first block", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());
        Assert.Equal(page.Editor.Text!.Length, page.Editor.CaretIndex);
    });

    [Fact]
    public Task TheArrows_LeaveABlockOnlyFromItsFirstAndLastLine() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Block(2));
        var editor = page.Editor;

        // The caret is at the end, on the second line.
        page.Window.Press(Key.Up);
        Assert.Same(editor, page.Window.Focused());
        Assert.True(editor.CaretIndex <= "line one".Length);
        page.Window.Press(Key.Down);
        Assert.Same(editor, page.Window.Focused());
        page.Window.Press(Key.Down);

        Assert.Equal("last block", page.Editor.Text);
        Assert.Equal(0, page.Editor.CaretIndex);

        page.Window.Press(Key.Up);
        Assert.Equal("line one\nline two", page.Editor.Text);
    });

    [Fact]
    public Task AWrappedLine_CountsAsSeveralLines() => Run(() =>
    {
        var wrapped = string.Join(' ', Enumerable.Repeat("wrapping", 30));
        var page = new Page($"before\n\n{wrapped}\n");
        page.Window.Click(page.Block(1));

        page.Window.Press(Key.Up);
        Assert.Equal(wrapped, page.Editor.Text);

        page.Editor.CaretIndex = 0;
        page.Window.Press(Key.Up);
        Assert.Equal("before", page.Editor.Text);
    });

    [Fact]
    public Task TheAddArea_StartsABlockByClickEnterOrSpace() => Run(() =>
    {
        var page = new Page();
        var area = page.View.FindControl<Border>("AddArea")!;

        page.Window.Click(area);
        Assert.Equal(5, page.Model.Blocks.Count);
        Assert.Same(page.Editor, page.Window.Focused());

        // Left empty, the block disappears again.
        page.Window.Press(Key.Escape);
        Assert.Equal(4, page.Model.Blocks.Count);

        foreach (var key in new[] { Key.Enter, Key.Space })
        {
            area.Focus();
            page.Window.Press(key);
            Assert.Same(page.Editor, page.Window.Focused());
            page.Window.Press(Key.Escape);
        }

        area.Focus();
        page.Window.Press(Key.Up);
        Assert.Same(page.Block(3), page.Window.Focused());
    });

    [Fact]
    public Task ACheckBox_TicksTheTaskWithoutOpeningTheBlock() => Run(() =>
    {
        var page = new Page("- [ ] write tests\n- a bullet\n- 09:30 a time\n");
        var box = page.View.Visible<CheckBox>().Single();

        page.Window.Click(box);

        Assert.Contains("- [x] write tests", page.Saved);
        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
        var done = page.View.Visible<MarkdownTextBlock>().First();
        Assert.Equal(TextDecorations.Strikethrough, done.TextDecorations);
        Assert.True(page.View.Visible<CheckBox>().Single().IsChecked);
        Assert.Single(page.View.Visible<TextBlock>(), text => text.Text == "•");
        Assert.Single(page.View.Visible<TextBlock>(), text => text.Text == "09:30");
    });

    [Fact]
    public Task ANewNote_AsksForItsTitleAndEnterRenamesIt() => Run(() =>
    {
        var page = new Page();
        var title = page.View.FindControl<TextBox>("TitleBox")!;

        page.Window.Click(page.View.FindControl<Button>("NewNoteButton")!);
        Assert.Same(title, page.Window.Focused());
        Assert.Equal("Untitled", title.SelectedText);

        page.Window.Type("Shopping");
        page.Window.Press(Key.Enter);

        Assert.Equal("Shopping", page.Model.Title);
        Assert.NotNull(page.Store.Read("Shopping"));
        Assert.NotSame(title, page.Window.Focused());
    });

    [Fact]
    public Task TheTitle_ComesBackWithEscapeAndRenamesWhenLeft() => Run(() =>
    {
        var page = new Page();
        var title = page.View.FindControl<TextBox>("TitleBox")!;

        title.Focus();
        title.SelectAll();
        page.Window.Type("Other");
        page.Window.Press(Key.Escape);
        Assert.Equal("Note", title.Text);
        Assert.Equal("Note", page.Model.Title);

        title.Focus();
        title.SelectAll();
        page.Window.Type("scratchpad");
        page.Search.Focus();
        Settle();
        Assert.Equal("Note", title.Text);
        Assert.True(page.Model.HasError);
        Assert.Contains("error", page.View.FindControl<TextBlock>("SaveStateText")!.Classes);

        title.Focus();
        title.SelectAll();
        page.Window.Type("Renamed");
        page.Search.Focus();
        Settle();
        Assert.Equal("Renamed", page.Model.Title);

        // The binding still follows after all of this.
        page.Model.Open("scratchpad");
        page.Model.Open("Renamed");
        Settle();
        Assert.Equal("Renamed", title.Text);
    });

    [Fact]
    public Task TheList_SelectsNotesAndTheButtonsFollow() => Run(() =>
    {
        var page = new Page();
        var delete = page.View.FindControl<Button>("DeleteButton")!;
        var pin = page.View.FindControl<Button>("PinButton")!;
        var hint = page.View.FindControl<TextBlock>("SearchHint")!;
        Assert.True(delete.IsVisible);
        Assert.False(pin.IsVisible);

        page.Window.Click(page.View.Visible<Button>().First(button => button.Classes.Contains("note")));
        Assert.True(page.Model.IsScratchpad);
        Assert.False(delete.IsVisible);
        Assert.True(pin.IsVisible);
        Assert.Equal("", pin.Content);

        page.Window.Click(pin);
        Assert.True(page.Model.IsPinned);
        Assert.Equal("", pin.Content);

        page.Search.Focus();
        page.Window.Type("zzz");
        Assert.Equal("zzz", page.Model.SearchText);
        Assert.False(hint.IsVisible);
    });

    [Fact]
    public Task Markdown_BecomesRuns() => Run(() =>
    {
        var block = new MarkdownTextBlock { Markdown = "a **b** *c* `d`", FontSize = 12.5 };
        Show(block);

        var runs = block.Inlines!.Cast<Run>().ToList();
        Assert.Equal(["a ", "b", " ", "c", " ", "d"], runs.Select(run => run.Text));
        Assert.Equal(FontWeight.SemiBold, runs[1].FontWeight);
        Assert.Equal(FontStyle.Italic, runs[3].FontStyle);
        Assert.Equal(11.5, runs[5].FontSize);
        Assert.Contains("Cascadia Mono", runs[5].FontFamily.FamilyNames);
        Assert.NotNull(runs[5].Background);

        block.Markdown = null;
        Assert.Empty(block.Inlines!);
    });

    [Fact]
    public Task TheSettingsPage_ShowsAndStoresTheChoice() => Run(() =>
    {
        var store = new NotesSettingsStore();
        var view = (NotesSettingsView)new NotesSettingsPage(new NotesSettingsSource(store)).CreateView();
        var window = Show(view, 620, 300);
        var combo = view.FindControl<ComboBox>("CompletedTasksBox")!;
        Assert.Single(view.Visible<TextBlock>(), text => text.Text == "Move to the archive note");

        combo.SelectedIndex = 1;
        Settle();

        Assert.Equal(CompletedTaskHandling.Delete, store.Notes.CompletedTasks);
        var folder = view.FindControl<TextBox>("DirectoryBox")!;
        folder.Focus();
        folder.SelectAll();
        window.Type("/tmp/elsewhere");
        Assert.Null(store.Notes.Directory);
        combo.Focus();
        Settle();
        Assert.Equal("/tmp/elsewhere", store.Notes.Directory);
    });

    // What the windowing system does when another window is activated; there is none here.
    internal static void Deactivate(Window window)
    {
        var method = typeof(WindowBase).GetMethod("HandleDeactivated", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        method.Invoke(window, null);
        Settle();
    }

    /// <summary>The widget on a note called "Note".</summary>
    private sealed class Page
    {
        public Page(string text = Note)
        {
            Store.Write("Note", text);
            Model = new NotesWidgetViewModel(Store, new NotesSettingsSource(new NotesSettingsStore()), new ManualTimeProvider(new DateTime(2026, 11, 27, 15, 42, 0)));
            Model.Start();
            Model.Open("Note");
            View = new NotesWidgetView { DataContext = Model };
            Window = Show(View);
        }

        public InMemoryNoteStore Store { get; } = new();

        public NotesWidgetViewModel Model { get; }

        public NotesWidgetView View { get; }

        public Window Window { get; }

        public string Saved => Store.Read("Note")!;

        public TextBox Search => View.FindControl<TextBox>("SearchBox")!;

        /// <summary>The one text field of a block that is shown.</summary>
        public TextBox Editor => View.Visible<TextBox>().Single(box => box.Classes.Contains("editor"));

        public Grid Block(int index) => View.All<Grid>().Where(grid => grid.Classes.Contains("block")).ElementAt(index);
    }
}

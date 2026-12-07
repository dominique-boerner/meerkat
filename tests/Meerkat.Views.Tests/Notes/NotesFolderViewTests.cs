using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Notes;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.Tests.Notes;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;
using static Meerkat.Views.Tests.Headless;

namespace Meerkat.Views.Tests.Notes;

/// <summary>The folders of the list: opening, the menu of a row, its keys, dragging and the question before deleting.</summary>
public sealed class NotesFolderViewTests
{
    [Fact]
    public Task AClickOnAFolder_ShowsAndHidesWhatIsInIt() => Run(() =>
    {
        var page = new Page();

        page.Window.Click(page.Button("Work"));
        Assert.Equal(["Scratchpad", "Private", "Work", "Clients", "Plan", "Ideas"], page.Titles);

        page.Window.Click(page.Button("Work"));
        Assert.Equal(["Scratchpad", "Private", "Work", "Ideas"], page.Titles);
    });

    [Fact]
    public Task TheTitle_SaysWhichFoldersTheNoteIsIn() => Run(() =>
    {
        var page = new Page();
        var path = page.View.FindControl<TextBlock>("FolderPath")!;
        Assert.False(path.IsVisible);

        page.Model.Open("Work/Clients/Acme");
        Settle();

        Assert.True(path.IsVisible);
        Assert.Equal("Work › Clients  ›", path.Text);
    });

    [Fact]
    public Task TheButtonsAboveTheList_AddAndCollapse() => Run(() =>
    {
        var page = new Page();

        page.Window.Click(page.View.FindControl<Button>("NewFolderButton")!);
        Assert.Equal("New folder", page.NameField.Text);
        Assert.Same(page.NameField, page.Window.Focused());
        Assert.Equal("New folder", page.NameField.SelectedText);
        page.Window.Type("Archive 2025");
        page.Window.Press(Key.Enter);
        Assert.Contains("Archive 2025", page.Store.ListFolders());

        page.Window.Click(page.Button("Work"));
        page.Window.Click(page.View.FindControl<Button>("CollapseButton")!);
        Assert.DoesNotContain("Clients", page.Titles);
    });

    [Fact]
    public Task F2_RenamesAFolderAndEscapeKeepsItsName() => Run(() =>
    {
        var page = new Page();
        var reached = 0;
        page.Window.KeyDown += (_, e) => reached += e.Key == Key.Escape ? 1 : 0;

        page.Button("Work").Focus();
        page.Window.Press(Key.F2);
        Assert.Same(page.NameField, page.Window.Focused());
        page.Window.Type("Job");
        page.Window.Press(Key.Escape);
        Assert.Contains("Work", page.Titles);

        // The panel must not close because of it.
        Assert.Equal(0, reached);

        page.Button("Work").Focus();
        page.Window.Press(Key.F2);
        page.Window.Type("Job");
        page.Window.Press(Key.Enter);
        Assert.Contains("Job", page.Titles);
        Assert.NotNull(page.Store.Read("Job/Plan"));
    });

    [Fact]
    public Task TheNameOfAFolder_IsKeptWhenTheFieldOrTheWindowIsLeft() => Run(() =>
    {
        var page = new Page();
        page.Model.BeginRenameFolder("Private");
        Settle();
        page.Window.Type("Personal");

        page.View.FindControl<TextBox>("SearchBox")!.Focus();
        Settle();
        Assert.Contains("Personal", page.Titles);

        page.Model.BeginRenameFolder("Personal");
        Settle();
        page.Window.Type("Home");
        NotesWidgetViewTests.Deactivate(page.Window);
        Assert.Contains("Home", page.Titles);
    });

    [Fact]
    public Task Delete_AsksFirstAndEscapeAnswersNo() => Run(() =>
    {
        var page = new Page();
        var question = page.View.FindControl<Grid>("Question")!;
        var reached = 0;
        page.Window.KeyDown += (_, e) => reached += e.Key == Key.Escape ? 1 : 0;
        Assert.False(question.IsVisible);

        page.Button("Work").Focus();
        page.Window.Press(Key.Delete);

        Assert.True(question.IsVisible);
        Assert.Equal("Delete “Work”?", page.View.FindControl<TextBlock>("QuestionTitle")!.Text);
        Assert.StartsWith("1 subfolder and 2 notes go to the ", page.View.FindControl<TextBlock>("QuestionText")!.Text);
        Assert.Same(page.View.FindControl<Button>("CancelButton"), page.Window.Focused());

        page.Window.Press(Key.Escape);
        Assert.False(question.IsVisible);
        Assert.Equal(0, reached);
        Assert.NotNull(page.Store.Read("Work/Plan"));

        page.Button("Work").Focus();
        page.Window.Press(Key.Delete);
        page.Window.Click(page.View.FindControl<Button>("ConfirmButton")!);
        Assert.Null(page.Store.Read("Work/Plan"));
        Assert.DoesNotContain("Work", page.Titles);
    });

    [Fact]
    public Task CtrlN_AddsANoteToTheFolder() => Run(() =>
    {
        var page = new Page();
        page.Button("Private").Focus();

        page.Window.Press(Key.N, RawInputModifiers.Control);

        Assert.NotNull(page.Store.Read("Private/Untitled"));
        Assert.Same(page.View.FindControl<TextBox>("TitleBox"), page.Window.Focused());
    });

    [Fact]
    public Task TheMenu_FitsTheRow() => Run(() =>
    {
        var page = new Page();

        var folder = page.OpenMenu("Work");
        // A Mac calls its file manager by its name.
        var fileManager = OperatingSystem.IsMacOS() ? "Show in Finder" : "Open in file manager";
        Assert.Equal(["New note here", "New subfolder", "Rename", fileManager, "Move to", "Delete …"], Headers(folder));
        folder.Close();

        var note = page.OpenMenu("Ideas");
        Assert.Equal(["Move to", "Move to the trash"], Headers(note));
        Assert.Equal(["Private", "Work", "Work › Clients"], Headers(note.Items.OfType<MenuItem>().First().Items));
        note.Close();

        // The scratchpad stays where it is, and there is no empty box either.
        Assert.False(page.OpenMenu("Scratchpad").IsOpen);
    });

    [Fact]
    public Task EntriesOfPlugins_HaveAPartOfTheirOwnInTheMenuAndRun() => Run(() =>
    {
        var errorLog = new ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-tests", "menu.log"));
        var apps = new MeerkatApps(new WidgetReports(errorLog), errorLog);
        var asked = new List<string>();
        apps.For("Acme.Summaries").Notes.NoteMenu.Add(new Contribution<NoteContext>
        {
            Id = "summarize",
            Label = "Summarize",
            Run = (note, _) =>
            {
                asked.Add(note.Title);
                return Task.FromResult(WidgetActionResult.Done);
            },
        });
        var page = new Page(app: apps.For(MeerkatApps.BuiltIn));

        var folder = page.OpenMenu("Work");
        Assert.DoesNotContain("Summarize", Headers(folder));
        folder.Close();
        Settle();

        var scratchpad = page.OpenMenu("Scratchpad");
        Assert.True(scratchpad.IsOpen);
        Assert.Equal(["Summarize"], Headers(scratchpad));
        scratchpad.Close();
        Settle();

        var note = page.OpenMenu("Ideas");
        Assert.Equal(["Move to", "Summarize", "Move to the trash"], Headers(note));
        Assert.Equal(2, note.Items.OfType<Separator>().Count());
        var entry = note.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Summarize"));
        Assert.Equal("From the plugin Acme.Summaries", ToolTip.GetTip(entry));

        entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle();

        Assert.Equal(["Ideas"], asked);
    });

    [Fact]
    public Task AnUnderscore_IsPartOfTheNameInTheMenu() => Run(() =>
    {
        var page = new Page();
        page.Store.CreateFolder("my_folder");
        page.Model.Refresh();
        Settle();

        var move = page.OpenMenu("Ideas").Items.OfType<MenuItem>().First();

        Assert.Contains("my_folder", Headers(move.Items));
        Assert.All(move.Items.OfType<MenuItem>(), item => Assert.Null(item.HotKey));
    });

    [Fact]
    public Task MoveTo_PutsANoteIntoAFolder() => Run(() =>
    {
        var page = new Page();
        var menu = page.OpenMenu("Ideas");
        var target = menu.Items.OfType<MenuItem>().First().Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Private"));

        target.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle();

        Assert.NotNull(page.Store.Read("Private/Ideas"));
        Assert.Null(page.Store.Read("Ideas"));
    });

    [Fact]
    public Task TheButtonOfARow_OpensItsMenuAndIsNotOnTheScratchpad() => Run(() =>
    {
        var page = new Page();
        var more = page.Row("Work").Visible<Button>();
        Assert.DoesNotContain(more, button => button.Classes.Contains("more"));

        page.Hover("Work");
        var button = page.Row("Work").Visible<Button>().Single(candidate => candidate.Classes.Contains("more"));
        page.Window.Click(button);
        Assert.True(page.Row("Work").ContextMenu!.IsOpen);
        page.Row("Work").ContextMenu!.Close();
        Settle();

        page.Hover("Scratchpad");
        Assert.DoesNotContain(page.Row("Scratchpad").Visible<Button>(), candidate => candidate.Classes.Contains("more"));
    });

    [Fact]
    public Task ANoteDraggedOntoAFolder_MovesThere() => Run(() =>
    {
        var page = new Page();

        page.Drag("Ideas", page.Middle(page.Row("Private")));

        Assert.NotNull(page.Store.Read("Private/Ideas"));
        Assert.Null(page.Store.Read("Ideas"));
        Assert.False(page.View.FindControl<Border>("DragChip")!.IsVisible);
    });

    [Fact]
    public Task WhatIsDragged_IsShownWithTheFolderItWouldGoTo() => Run(() =>
    {
        var page = new Page();

        page.Drag("Ideas", page.Middle(page.Row("Private")), release: false);

        Assert.True(page.View.FindControl<Border>("DragChip")!.IsVisible);
        Assert.Contains("drop", page.Row("Private").Classes);
        page.Window.Press(Key.Escape);
        page.Window.MouseUp(page.Middle(page.Row("Private")), MouseButton.Left, RawInputModifiers.None);
        Settle();
        Assert.NotNull(page.Store.Read("Ideas"));
    });

    [Fact]
    public Task AFolderDraggedBesideTheRows_ComesBackToTheTop() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Button("Work"));
        // Where the list has no rows any more.
        var below = new Point(page.Middle(page.Row("Ideas")).X, page.Window.Height - 60);

        page.Drag("Clients", below);

        Assert.NotNull(page.Store.Read("Clients/Acme"));
    });

    [Fact]
    public Task AFolder_CannotBeDraggedIntoWhatItHolds() => Run(() =>
    {
        var page = new Page();
        page.Window.Click(page.Button("Work"));

        page.Drag("Work", page.Middle(page.Row("Clients")));

        Assert.NotNull(page.Store.Read("Work/Clients/Acme"));
        Assert.False(page.Model.HasError);
    });

    [Fact]
    public Task AClosedFolder_OpensWhenSomethingIsHeldOverIt() => Run(() =>
    {
        var page = new Page();

        page.Drag("Ideas", page.Middle(page.Row("Work")), release: false);
        Assert.DoesNotContain("Clients", page.Titles);

        // Timers run only while the dispatcher does.
        using var moment = new CancellationTokenSource(TimeSpan.FromSeconds(1.5));
        Dispatcher.UIThread.MainLoop(moment.Token);
        Settle();

        Assert.Contains("Clients", page.Titles);
        page.Window.Press(Key.Escape);
    });

    [Fact]
    public Task ASearch_MarksWhatItFoundAndNamesTheFolder() => Run(() =>
    {
        var page = new Page();

        page.Model.SearchText = "acme";
        Settle();

        var row = page.Row("Acme");
        var title = row.Visible<HighlightTextBlock>().First();
        Assert.Equal("Acme", title.Inlines!.OfType<Run>().Single(run => run.Foreground is not null && run.Text!.Length > 0 && run.FontWeight == Avalonia.Media.FontWeight.SemiBold).Text);
        Assert.Contains(row.Visible<TextBlock>(), text => text.Text == "Work › Clients");
    });

    [Fact]
    public Task TheWidthOfTheList_IsKeptAndADoubleClickResetsIt() => Run(() =>
    {
        var settings = new NotesSettingsStore();
        settings.Notes.ListWidth = 260;
        var page = new Page(settings);
        var layout = page.View.FindControl<Grid>("Layout")!;
        Assert.Equal(260, layout.ColumnDefinitions[0].ActualWidth);
        var splitter = page.View.FindControl<GridSplitter>("Splitter")!;
        var from = page.Middle(splitter);

        page.Window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
        page.Window.MouseMove(from + new Point(40, 0), RawInputModifiers.LeftMouseButton);
        page.Window.MouseUp(from + new Point(40, 0), MouseButton.Left, RawInputModifiers.None);
        Settle();
        Assert.Equal(300, settings.Notes.ListWidth);

        splitter.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!));
        Settle();
        Assert.Null(settings.Notes.ListWidth);
        Assert.Equal(NotesWidgetViewModel.DefaultListWidth, layout.ColumnDefinitions[0].ActualWidth);
    });

    private static List<string?> Headers(System.Collections.IEnumerable items) => [.. items.OfType<MenuItem>().Select(item => (string?)item.Header)];

    private static List<string?> Headers(ContextMenu menu) => Headers(menu.Items);

    /// <summary>The widget with two folders, one in another, and a note beside them.</summary>
    private sealed class Page
    {
        public Page(NotesSettingsStore? settings = null, IMeerkatApp? app = null)
        {
            Store.Write("Work/Plan", "the plan");
            Store.Write("Work/Clients/Acme", "notes about acme");
            Store.Write("Ideas", "an idea");
            Store.CreateFolder("Private");
            Model = new NotesWidgetViewModel(Store, new NotesSettingsSource(settings ?? new NotesSettingsStore()), new ManualTimeProvider(new DateTime(2026, 11, 27, 15, 42, 0)), commands: null, app);
            Model.Start();
            View = new NotesWidgetView { DataContext = Model };
            Window = Show(View, 640);
        }

        public InMemoryNoteStore Store { get; } = new();

        public NotesWidgetViewModel Model { get; }

        public NotesWidgetView View { get; }

        public Window Window { get; }

        public List<string> Titles => [.. Model.Notes.Select(item => item.Title)];

        public TextBox NameField => View.Visible<TextBox>().Single(box => box.Classes.Contains("folderName"));

        public Grid Row(string title) => View.All<Grid>().Single(grid => grid.Classes.Contains("row") && grid.DataContext is NoteListItemViewModel item && item.Title == title);

        public Button Button(string title) => Row(title).All<Button>().Single(button => button.Classes.Contains("note"));

        public Point Middle(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

        public void Hover(string title)
        {
            Settle();
            Window.MouseMove(Middle(Row(title)), RawInputModifiers.None);
            Settle();
        }

        public ContextMenu OpenMenu(string title)
        {
            var row = Row(title);
            Settle();
            var middle = Middle(row);
            Window.MouseMove(middle, RawInputModifiers.None);
            Window.MouseDown(middle, MouseButton.Right, RawInputModifiers.None);
            Window.MouseUp(middle, MouseButton.Right, RawInputModifiers.None);
            Settle();
            return row.ContextMenu!;
        }

        public void Drag(string title, Point to, bool release = true)
        {
            Settle();
            var from = Middle(Row(title));
            Window.MouseMove(from, RawInputModifiers.None);
            Window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
            Window.MouseMove(from + new Point(12, 0), RawInputModifiers.LeftMouseButton);
            Settle();
            Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Settle();
            if (release)
            {
                Window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
                Settle();
            }
        }
    }
}

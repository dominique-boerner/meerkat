using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Meerkat.Tests.Notes;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;
using static Meerkat.Views.Tests.Headless;

namespace Meerkat.Views.Tests.Notes;

/// <summary>The notes on offer while a link is typed in a block.</summary>
public sealed class NotesLinkPickerViewTests
{
    [Fact]
    public Task TypingTheBrackets_OffersTheNotesAndEnterWritesTheLink() => Run(() =>
    {
        var page = new Page();
        Assert.False(page.Picker.IsVisible);

        page.Window.Type(" [[");
        Assert.True(page.Picker.IsVisible);
        Assert.Equal(["Retro", "Retro", "Ideas", "Scratchpad"], page.Offered.Select(note => note.Title));
        Assert.Equal(0, page.List.SelectedIndex);

        page.Window.Type("id");
        Picture(page.Window, "link-picker");
        Assert.Equal(["Ideas", "id"], page.Offered.Select(note => note.Title));

        page.Window.Press(Key.Enter);

        Assert.False(page.Picker.IsVisible);
        Assert.Equal("read the manual [[Ideas]]", page.Editor.Text);
        Assert.Equal(page.Editor.Text!.Length, page.Editor.CaretIndex);
        Assert.Same(page.Editor, page.Window.Focused());
    });

    [Fact]
    public Task TheArrowKeys_ChooseAndTabWritesTheLink() => Run(() =>
    {
        var page = new Page();
        page.Window.Type(" [[ret");
        Assert.Equal(["Work/Retro", "Private/Retro", "Work/ret"], page.Offered.Select(note => note.Name));

        page.Window.Press(Key.Down);
        Assert.Equal(1, page.List.SelectedIndex);
        page.Window.Press(Key.Up);
        page.Window.Press(Key.Up);
        Assert.Equal(2, page.List.SelectedIndex);
        page.Window.Press(Key.Down);
        page.Window.Press(Key.Down);
        Assert.Equal(1, page.List.SelectedIndex);

        page.Window.Press(Key.Tab);

        // The one in another folder is named with its folder; the block is still the one being edited.
        Assert.Equal("read the manual [[Private/Retro]]", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());
    });

    [Fact]
    public Task Escape_ClosesTheNotesOnOfferFirstAndTheEditingNext() => Run(() =>
    {
        var page = new Page();
        var reached = 0;
        page.Window.KeyDown += (_, e) => reached += e.Key == Key.Escape ? 1 : 0;
        page.Window.Type(" [[re");

        page.Window.Press(Key.Escape);
        Assert.False(page.Picker.IsVisible);
        Assert.Contains(page.Model.Blocks, block => block.IsEditing);

        // Enter is a new line again, and the next Escape ends the editing.
        page.Window.Press(Key.Escape);
        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
        Assert.Equal("read the manual [[re\n", page.Store.Read("Work/Plan"));
        Assert.Equal(0, reached);
    });

    [Fact]
    public Task AClickOnANote_WritesTheLinkAndKeepsTheBlockOpen() => Run(() =>
    {
        var page = new Page();
        page.Window.Type(" [[");

        page.Window.Click(page.Row("Ideas"));

        Assert.False(page.Picker.IsVisible);
        Assert.Equal("read the manual [[Ideas]]", page.Editor.Text);
        Assert.Same(page.Editor, page.Window.Focused());
        Assert.Contains(page.Model.Blocks, block => block.IsEditing);
    });

    [Fact]
    public Task TheLastRow_CreatesTheNoteThatWasTyped() => Run(() =>
    {
        var page = new Page();
        page.Window.Type(" [[Budget 2027");
        var create = Assert.Single(page.Offered);
        Assert.True(create.IsNew);
        Assert.Single(page.Picker.Visible<TextBlock>(), text => text.Text == "Create note “Budget 2027”");

        page.Window.Press(Key.Enter);

        Assert.Equal(string.Empty, page.Store.Read("Work/Budget 2027"));
        Assert.Equal("read the manual [[Budget 2027]]", page.Editor.Text);
        Assert.Equal("Plan", page.Model.Title);
        Assert.Contains("Budget 2027", page.Model.Notes.Select(note => note.Title));
    });

    [Fact]
    public Task WhereTheLinkEnds_TheNotesAreOfferedNoMore() => Run(() =>
    {
        var page = new Page();
        page.Window.Type(" [[re");
        Assert.True(page.Picker.IsVisible);

        page.Window.Type("]]");
        Assert.False(page.Picker.IsVisible);

        // Going back into a link that is written does not offer them again; typing in it does.
        page.Window.Press(Key.Left);
        page.Window.Press(Key.Left);
        Assert.False(page.Picker.IsVisible);
        page.Window.Type("t");
        Assert.True(page.Picker.IsVisible);
        Assert.Equal(["Work/Retro", "Private/Retro", "Work/ret"], page.Offered.Select(note => note.Name));

        page.Window.Press(Key.Enter);
        Assert.Equal("read the manual [[Retro]]", page.Editor.Text);

        // Leaving the block takes them away as well.
        page.Window.Type(" [[");
        Assert.True(page.Picker.IsVisible);
        page.Model.CommitEditing();
        Settle();
        Assert.False(page.Picker.IsVisible);
    });

    [Fact]
    public Task TheNotesOnOffer_StayOnThePage() => Run(() =>
    {
        var page = new Page();
        page.Window.Type(" and so on and so on and so on and so on and so on and so on and so on [[");

        var box = page.Picker;
        var place = box.TranslatePoint(default, page.View)!.Value;
        Assert.True(place.X >= 0 && place.X + box.Bounds.Width <= page.View.Bounds.Width, $"Off the page: {place.X}.");
        Assert.True(place.Y >= 0 && place.Y + box.Bounds.Height <= page.View.Bounds.Height, $"Off the page: {place.Y}.");

        // It opens below the line that is being written.
        var editor = page.Editor.TranslatePoint(default, page.View)!.Value;
        Assert.True(place.Y > editor.Y, $"Above the field: {place.Y} and {editor.Y}.");
    });

    // Set MEERKAT_PICTURES to a folder to see what the tests see.
    private static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            Settle();
            using var file = File.Create(Path.Combine(folder, $"notes-{name}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    /// <summary>A note with its one block open, and other notes to link to: two of them with the same title.</summary>
    private sealed class Page
    {
        public Page()
        {
            Store.Write("Ideas", "an idea");
            Store.Now = Store.Now.AddHours(1);
            Store.Write("Private/Retro", "another one");
            Store.Now = Store.Now.AddHours(1);
            Store.Write("Work/Retro", "what went well");
            Store.Now = Store.Now.AddHours(1);
            Store.Write("Work/Plan", "read the manual\n");
            Model = new NotesWidgetViewModel(Store, new NotesSettingsSource(new NotesSettingsStore()), new ManualTimeProvider(new DateTime(2026, 11, 27, 19, 42, 0)));
            Model.Start();
            Model.Open("Work/Plan");
            View = new NotesWidgetView { DataContext = Model };
            Window = Show(View, 640);
            Window.Click(View.All<Grid>().First(grid => grid.Classes.Contains("block")));
        }

        public InMemoryNoteStore Store { get; } = new();

        public NotesWidgetViewModel Model { get; }

        public NotesWidgetView View { get; }

        public Window Window { get; }

        public Border Picker => View.FindControl<Border>("LinkPickerBox")!;

        public ListBox List => View.FindControl<ListBox>("LinkList")!;

        public List<LinkSuggestion> Offered => [.. List.Items.Cast<LinkSuggestion>()];

        public TextBox Editor => View.Visible<TextBox>().Single(box => box.Classes.Contains("editor"));

        public ListBoxItem Row(string title) => List.All<ListBoxItem>().Single(row => row.DataContext is LinkSuggestion note && note.Title == title);
    }
}

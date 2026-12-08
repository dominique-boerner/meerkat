using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Notes;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;
using static Meerkat.Views.Tests.Headless;

namespace Meerkat.Views.Tests.Notes;

/// <summary>Links in a note: how they look, what a click on one does and what pasting an address makes.</summary>
public sealed class NotesLinkViewTests
{
    // What the first line shows: "See ", the icon of a note and a space, "Retro" and so on.
    private const int InSee = 1;
    private const int InRetro = 8;
    private const int InBudget = 17;
    private const int InTheDocs = 29;

    [Fact]
    public Task ALine_ShowsItsLinksAndWhichOfThemLeadNowhereYet() => Run(() =>
    {
        var page = new Page();
        Picture(page.Window, "links");

        Assert.Equal(
            [new NoteLink(LinkKind.Note, "Retro"), new NoteLink(LinkKind.Note, "Budget"), new NoteLink(LinkKind.Web, "https://example.org/docs")],
            page.Line.ShownLinks);
        Assert.Equal("See \uE8A5\u00A0Retro, \uE8A5\u00A0Budget and the docs\u00A0\uE8A7.", string.Concat(page.Runs.Select(run => run.Text)));

        // A note that is there is underlined, one that is not has a dashed line under it.
        Assert.Null(page.RunWith("Retro").TextDecorations![0].StrokeDashArray);
        Assert.NotNull(page.RunWith("Budget").TextDecorations![0].StrokeDashArray);
        Assert.NotEqual(page.RunWith("Retro").Foreground, page.RunWith("Budget").Foreground);
        Assert.Equal(page.RunWith("Retro").Foreground, page.RunWith("the docs").Foreground);
        Assert.Null(page.RunWith("See ").TextDecorations);

        // The line says so as soon as the note is written, by whatever program.
        page.Store.ChangeExternally("Work/Budget", "numbers");
        Settle();
        Assert.Null(page.RunWith("Budget").TextDecorations![0].StrokeDashArray);
        Assert.Equal(page.RunWith("Retro").Foreground, page.RunWith("Budget").Foreground);
    });

    [Fact]
    public Task AClickOnALink_OpensTheNoteAndNotTheEditor() => Run(() =>
    {
        var page = new Page();

        page.Window.ClickAt(page.At(InRetro));

        Assert.Equal("Retro", page.Model.Title);
        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
    });

    [Fact]
    public Task AClickBesideALink_OpensTheEditorAsBefore() => Run(() =>
    {
        var page = new Page();

        page.Window.ClickAt(page.At(InSee));

        Assert.Equal("Plan", page.Model.Title);
        Assert.Contains(page.Model.Blocks, block => block.IsEditing);
    });

    [Fact]
    public Task AClickOnALinkToANoteThatIsNotThere_CreatesIt() => Run(() =>
    {
        var page = new Page();

        page.Window.ClickAt(page.At(InBudget));

        Assert.Equal("Budget", page.Model.Title);
        Assert.Equal(string.Empty, page.Store.Read("Work/Budget"));
    });

    [Fact]
    public Task AClickOnALinkToAWebsite_OpensTheBrowser() => Run(() =>
    {
        var page = new Page();

        page.Window.ClickAt(page.At(InTheDocs));

        Assert.Equal([new Uri("https://example.org/docs")], page.Commands.OpenedUrls);
        Assert.Equal("Plan", page.Model.Title);
        Assert.DoesNotContain(page.Model.Blocks, block => block.IsEditing);
    });

    [Fact]
    public Task ALinkUnderThePointer_SaysWhereItLeads() => Run(() =>
    {
        var page = new Page();

        page.Window.MouseMove(page.At(InSee), RawInputModifiers.None);
        Assert.Null(ToolTip.GetTip(page.Line));
        Assert.NotEqual("Hand", page.Line.Cursor?.ToString());

        // A note shows how it begins: its title, its folder and its first lines.
        page.Window.MouseMove(page.At(InRetro), RawInputModifiers.None);
        var preview = Assert.IsType<StackPanel>(ToolTip.GetTip(page.Line));
        Assert.Equal(
            ["Retro", "Work", "What went well\nthe release was on time\nask Ada about the tests", "Click to open"],
            preview.Children.Cast<TextBlock>().Select(text => text.Text));
        Assert.Equal("Hand", page.Line.Cursor?.ToString());

        page.Window.MouseMove(page.At(InBudget), RawInputModifiers.None);
        Assert.Equal("Budget\nNot there yet. A click creates the note.", ToolTip.GetTip(page.Line));

        page.Window.MouseMove(page.At(InTheDocs), RawInputModifiers.None);
        Assert.Equal("https://example.org/docs\nOpens in your browser", ToolTip.GetTip(page.Line));

        page.Window.MouseMove(page.At(InSee), RawInputModifiers.None);
        Assert.Null(ToolTip.GetTip(page.Line));
        Assert.NotEqual("Hand", page.Line.Cursor?.ToString());
    });

    [Fact]
    public Task AnAddressPastedOverWords_MakesThemALink() => Run(async () =>
    {
        var page = new Page();
        page.Window.ClickAt(page.At(InSee, line: 1));
        var editor = page.Editor;
        Assert.Equal("read the manual first", editor.Text);
        editor.SelectionStart = 5;
        editor.SelectionEnd = 15;

        await page.Window.Clipboard!.SetTextAsync("https://example.org/manual");
        page.Window.Press(Key.V, RawInputModifiers.Control);
        await page.View.Pasted;
        Settle();
        Assert.Equal("read [the manual](https://example.org/manual) first", editor.Text);

        // Anything else replaces what is selected, as pasting does.
        editor.SelectionStart = 0;
        editor.SelectionEnd = 4;
        await page.Window.Clipboard!.SetTextAsync("skim");
        page.Window.Press(Key.V, RawInputModifiers.Control);
        await page.View.Pasted;
        Settle();
        Assert.Equal("skim [the manual](https://example.org/manual) first", editor.Text);

        // And with nothing selected the address is pasted as it is.
        editor.SelectionStart = editor.SelectionEnd = editor.CaretIndex = editor.Text!.Length;
        await page.Window.Clipboard!.SetTextAsync(" https://example.org");
        page.Window.Press(Key.V, RawInputModifiers.Control);
        await page.View.Pasted;
        Settle();
        Assert.Equal("skim [the manual](https://example.org/manual) first https://example.org", editor.Text);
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

    /// <summary>A note with links to a note beside it, to one that is not there and to a website.</summary>
    private sealed class Page
    {
        public Page()
        {
            Store.Write("Work/Plan", "See [[Retro]], [[Budget]] and [the docs](https://example.org/docs).\n\nread the manual first\n");
            Store.Write("Work/Retro", "# What went well\n\n- the release was on time\n- [ ] ask Ada about the tests\n");
            Model = new NotesWidgetViewModel(Store, new NotesSettingsSource(new NotesSettingsStore()), new ManualTimeProvider(new DateTime(2026, 11, 27, 15, 42, 0)), Commands);
            Model.Start();
            Model.Open("Work/Plan");
            View = new NotesWidgetView { DataContext = Model };
            Window = Show(View, 640);
        }

        public InMemoryNoteStore Store { get; } = new();

        public FakeOverlayCommands Commands { get; } = new();

        public NotesWidgetViewModel Model { get; }

        public NotesWidgetView View { get; }

        public Window Window { get; }

        public MarkdownTextBlock Line => Lines[0];

        public List<Run> Runs => [.. Line.Inlines!.Cast<Run>()];

        public TextBox Editor => View.Visible<TextBox>().Single(box => box.Classes.Contains("editor"));

        private List<MarkdownTextBlock> Lines => [.. View.Visible<MarkdownTextBlock>().Where(text => text.Classes.Contains("body"))];

        public Run RunWith(string text) => Runs.Single(run => run.Text == text);

        /// <summary>The middle of a character of a line, counted in what the line shows.</summary>
        public Point At(int character, int line = 0)
        {
            Settle();
            var text = Lines[line];
            var place = text.TextLayout.HitTestTextPosition(character);
            return text.TranslatePoint(new Point(text.Padding.Left + place.Center.X, text.Padding.Top + place.Center.Y), Window)!.Value;
        }
    }
}

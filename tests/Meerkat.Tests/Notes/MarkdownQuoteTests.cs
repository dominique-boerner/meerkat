using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Tests.Notes;

/// <summary>A line that starts with "&gt;" is what somebody else said or wrote.</summary>
public sealed class MarkdownQuoteTests
{
    [Theory]
    [InlineData("> My text", "My text")]
    [InlineData(">My text", "My text")]
    [InlineData("  > My text  ", "My text")]
    [InlineData("> with **bold** and `code`", "with **bold** and `code`")]
    [InlineData(">", "")]
    [InlineData("> > a quote within a quote", "> a quote within a quote")]
    public void ALineThatStartsWithTheMarker_IsAQuoteWithoutIt(string line, string text) =>
        Assert.Equal(new MarkdownLine(LineKind.Quote, text), MarkdownLine.Parse(line));

    [Theory]
    [InlineData("a > b", LineKind.Plain)]
    [InlineData("- > not at the start", LineKind.Bullet)]
    [InlineData("- [ ] > a task", LineKind.Task)]
    public void TheMarkerElsewhereInALine_IsText(string line, LineKind kind) =>
        Assert.Equal(kind, MarkdownLine.Parse(line).Kind);

    [Fact]
    public void ANote_ShowsItsQuotesAsLinesOfTheirBlock_AndKeepsThemAsWritten()
    {
        const string text = "Said in the review:\n> Ship it on Monday.\n> Not before.\n\nAfterwards\n";
        var store = new InMemoryNoteStore();
        store.Write("Review", text);
        var model = new NotesWidgetViewModel(store, new NotesSettingsSource(new InMemoryWidgetSettingsStore()), new ManualTimeProvider(new DateTime(2026, 12, 8, 9, 0, 0)));
        model.Start();
        model.Open("Review");

        var block = model.Blocks[0];
        Assert.Equal([LineKind.Plain, LineKind.Quote, LineKind.Quote], block.Lines.Select(line => line.Kind));
        Assert.Equal(["Said in the review:", "Ship it on Monday.", "Not before."], block.Lines.Select(line => line.Text));

        // Opened to be edited, the block is the Markdown it was written as.
        model.BeginEdit(block);
        Assert.Equal("Said in the review:\n> Ship it on Monday.\n> Not before.", block.EditText);
        model.CommitEditing();
        Assert.Equal(text, store.Read("Review"));
    }
}

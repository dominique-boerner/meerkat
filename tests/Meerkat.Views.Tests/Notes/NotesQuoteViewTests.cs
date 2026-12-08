using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Meerkat.Tests.Notes;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;
using static Meerkat.Views.Tests.Headless;

namespace Meerkat.Views.Tests.Notes;

public sealed class NotesQuoteViewTests
{
    [Fact]
    public Task AQuote_StandsApartByItsBar_AndIsShownWithoutItsMarker() => Run(() =>
    {
        var store = new InMemoryNoteStore();
        store.Write("Review", "Said in the review:\n> Ship it on **Monday**.\n> Not before.\n- an item\n");
        var model = new NotesWidgetViewModel(store, new NotesSettingsSource(new NotesSettingsStore()), new ManualTimeProvider(new DateTime(2026, 12, 8, 9, 0, 0)));
        model.Start();
        model.Open("Review");
        var view = new NotesWidgetView { DataContext = model };
        var window = Show(view);
        Picture(window, "quote");

        var lines = view.All<Grid>().Where(grid => grid.Classes.Contains("line")).ToList();
        Assert.Equal([false, true, true, false], lines.Select(line => line.Classes.Contains("quote")));
        Assert.Equal([false, true, true, false], lines.Select(line => line.Classed<Border>("quoteBar").IsVisible));

        // The marker is not shown, and what is bold in a quote is bold.
        var texts = lines.Select(line => line.Classed<MarkdownTextBlock>("body")).ToList();
        Assert.Equal("Ship it on **Monday**.", texts[1].Markdown);
        Assert.Equal(["Ship it on ", "Monday", "."], texts[1].Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(run => run.Text));

        // The bars of two lines that follow each other touch: they are the bar of one quote.
        var first = lines[1].Classed<Border>("quoteBar");
        var second = lines[2].Classed<Border>("quoteBar");
        var endOfFirst = first.TranslatePoint(new Point(0, first.Bounds.Height), window)!.Value.Y;
        var startOfSecond = second.TranslatePoint(default, window)!.Value.Y;
        Assert.True(startOfSecond <= endOfFirst + 0.5, $"The bars are apart: {endOfFirst} and {startOfSecond}.");
        window.Close();
    });

    // Set MEERKAT_PICTURES to a folder to see what the tests see.
    internal static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            Settle();
            using var file = File.Create(Path.Combine(folder, $"notes-{name}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }
}

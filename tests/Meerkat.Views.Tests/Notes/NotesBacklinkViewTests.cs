using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Meerkat.Tests.Notes;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;
using static Meerkat.Views.Tests.Headless;

namespace Meerkat.Views.Tests.Notes;

/// <summary>The notes that link to the open one, listed below it.</summary>
public sealed class NotesBacklinkViewTests
{
    [Fact]
    public Task BelowANote_AreTheNotesThatLinkToIt() => Run(() =>
    {
        var store = new InMemoryNoteStore();
        store.Write("Work/Retro", "what went well");
        store.Write("Work/Plan", "# Plan\n\n- [ ] read [[Retro]] before the meeting\n");
        store.Write("Ideas", "nothing about it");
        var model = new NotesWidgetViewModel(store, new NotesSettingsSource(new NotesSettingsStore()), new ManualTimeProvider(new DateTime(2026, 11, 27, 15, 42, 0)));
        model.Start();
        model.Open("Ideas");
        var view = new NotesWidgetView { DataContext = model };
        var window = Show(view, 640);
        var list = view.FindControl<StackPanel>("BacklinkList")!;
        Assert.False(list.IsVisible);

        model.Open("Work/Retro");
        Settle();
        Picture(window, "backlinks");

        Assert.True(list.IsVisible);
        Assert.Equal("Linked from 1 note", view.FindControl<TextBlock>("BacklinksTitle")!.Text);
        var row = Assert.Single(list.Visible<Button>());
        Assert.Equal("Plan", row.Classed<TextBlock>("title").Text);
        Assert.Equal("read Retro before the meeting", row.Classed<TextBlock>("line").Text);

        // Both stand on one line, the note first.
        var title = row.Classed<TextBlock>("title");
        var line = row.Classed<TextBlock>("line");
        Assert.Equal(title.TranslatePoint(default, row)!.Value.Y + (title.Bounds.Height / 2), line.TranslatePoint(default, row)!.Value.Y + (line.Bounds.Height / 2), 1.0);
        Assert.True(line.TranslatePoint(default, row)!.Value.X > title.TranslatePoint(default, row)!.Value.X + title.Bounds.Width);

        window.Click(row);

        Assert.Equal("Plan", model.Title);
        Assert.False(list.IsVisible);
        window.Close();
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
}

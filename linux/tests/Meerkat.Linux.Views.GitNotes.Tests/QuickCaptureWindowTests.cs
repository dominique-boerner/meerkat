using Avalonia.Controls;
using Avalonia.Input;
using Meerkat.Widgets.Notes.Scratchpad;
using Meerkat.Widgets.Notes.Views;
using static Meerkat.Linux.Views.GitNotes.Tests.Headless;

namespace Meerkat.Linux.Views.GitNotes.Tests;

public sealed class QuickCaptureWindowTests
{
    private readonly List<(string Text, CaptureKind Kind)> _saved = [];

    private bool _fails;
    private bool _isClosed;

    [Fact]
    public Task Enter_SavesAndCloses() => Run(() =>
    {
        var window = Open(CaptureKind.QuickNote);
        Assert.Same(window.FindControl<TextBox>("Input"), window.Focused());
        window.Type("a thought");

        window.Press(Key.Enter);

        Assert.Equal([("a thought", CaptureKind.QuickNote)], _saved);
        Assert.True(_isClosed);
    });

    [Fact]
    public Task Escape_Discards() => Run(() =>
    {
        var window = Open(CaptureKind.QuickNote);
        window.Type("never mind");

        window.Press(Key.Escape);

        Assert.Empty(_saved);
        Assert.True(_isClosed);
    });

    [Fact]
    public Task EnterOnAnEmptyField_OnlyCloses() => Run(() =>
    {
        Open(CaptureKind.Task).Press(Key.Enter);

        Assert.Empty(_saved);
        Assert.True(_isClosed);
    });

    [Fact]
    public Task AFailure_KeepsTheWindowOpenAndSaysSoUntilTheNextKey() => Run(() =>
    {
        _fails = true;
        var window = Open(CaptureKind.QuickNote);
        window.Type("keep me");

        window.Press(Key.Enter);

        Assert.False(_isClosed);
        Assert.StartsWith("Could not be saved", Hint(window), StringComparison.Ordinal);
        window.Type("!");
        Assert.StartsWith("→ Quick notes", Hint(window), StringComparison.Ordinal);
    });

    [Fact]
    public Task HintAndIcon_FollowTheKindOfEntry() => Run(() =>
    {
        var window = Open(CaptureKind.QuickNote);
        var glyph = window.FindControl<TextBlock>("Glyph")!;
        Assert.Equal("", glyph.Text);

        window.Type("[] call back");
        Assert.Equal("→ Tasks", Hint(window));
        Assert.Equal("", glyph.Text);
    });

    [Fact]
    public Task CallingItUpAgain_SwitchesTheKindAndKeepsTheText() => Run(() =>
    {
        var window = Open(CaptureKind.QuickNote);
        window.Type("half typed");

        window.Show(CaptureKind.Task);
        Settle();
        Assert.Equal("→ Tasks", Hint(window));
        window.Press(Key.Enter);

        Assert.Equal([("half typed", CaptureKind.Task)], _saved);
    });

    [Fact]
    public Task LeavingTheWindow_ClosesIt() => Run(() =>
    {
        NotesWidgetViewTests.Deactivate(Open(CaptureKind.QuickNote));

        Assert.True(_isClosed);
    });

    private static string Hint(Window window) => window.FindControl<TextBlock>("Hint")!.Text!;

    private QuickCaptureWindow Open(CaptureKind kind)
    {
        var window = new QuickCaptureWindow(kind, (text, as_) =>
        {
            if (!_fails)
            {
                _saved.Add((text, as_));
            }

            return !_fails;
        });
        window.Closed += (_, _) => _isClosed = true;
        window.Show();
        Settle();
        return window;
    }
}

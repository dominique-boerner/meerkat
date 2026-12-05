using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Overlay;
using Meerkat.Platform;

namespace Meerkat.Views.Tests;

public class ActionPaletteWindowTests
{
    private static readonly ScreenInfo Monitor = new("Test", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1, IsPrimary: true);

    [Fact]
    public Task Search_IsWorkedWithTheKeyboard() => Headless.Run(() =>
    {
        var ran = new List<string>();
        var (window, _) = Open(Action("first", "Restart container", ran), Action("second", "Open settings", ran));
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Press(Key.Down);
        window.Press(Key.Enter);

        Assert.Equal(["second"], ran);
        Assert.True(closed);
    });

    [Fact]
    public Task Typing_NarrowsTheListToWhatMatches() => Headless.Run(() =>
    {
        var ran = new List<string>();
        var (window, _) = Open(Action("first", "Restart container", ran), Action("second", "Open settings", ran));
        Assert.Same(window.FindControl<TextBox>("Input"), window.Focused());

        window.Type("sett");
        window.Press(Key.Enter);

        Assert.Equal(["second"], ran);
    });

    [Fact]
    public Task Escape_ClosesTheSearch() => Headless.Run(() =>
    {
        var (window, _) = Open();
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Press(Key.Escape);

        Assert.True(closed);
    });

    [Fact]
    public Task Window_IsCenteredOnTheMonitor_AndOnlyItsCardTakesThePointer() => Headless.Run(() =>
    {
        var ran = new List<string>();
        var (window, system) = Open(Action("first", "Restart container", ran));

        Assert.Equal((Monitor.WorkingArea.Width - (int)window.Width) / 2, window.Position.X);
        Assert.InRange(window.Position.Y, 0, Monitor.WorkingArea.Height / 2);
        Assert.Contains(OverlayWindowKind.Panel, system.Configured);

        // The room around the card holds its shadow; a click there belongs to the window below.
        var area = Assert.Single(system.Clickable!);
        Assert.True(area.Width < window.Bounds.Width);
        Assert.True(area.X > 0 && area.Y > 0);
        window.Close();
    });

    private static (ActionPaletteWindow Window, NoOverlayWindows System) Open(params PaletteAction[] actions)
    {
        var system = new NoOverlayWindows();
        var window = new ActionPaletteWindow(new ActionPaletteViewModel(actions, []), system);
        window.Open(Monitor);
        Headless.Settle(window);
        return (window, system);
    }

    private static PaletteAction Action(string id, string title, List<string> ran) => new(null, "Meerkat", string.Empty, new WidgetAction
    {
        Id = id,
        Title = title,
        Run = (_, _) =>
        {
            ran.Add(id);
            return Task.FromResult(WidgetActionResult.Done);
        },
    });
}

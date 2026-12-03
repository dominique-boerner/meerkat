using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;
using Meerkat.App.SettingsUi;

namespace Meerkat.App.Linux.Tests;

public sealed class WindowTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public Task TheStatusBar_IsADockInsideTheWorkingAreaAndOnlyBarAndCardsTakeClicks() => Headless.RunAsync(() =>
    {
        var windows = new FakeWindowSystem();
        var (window, viewModel) = CreateStatusBar(windows);
        var area = new PixelRect(0, 0, 1000, 600);

        window.SetWorkingArea(area);
        window.SetPosition(1, 1);
        window.Reveal();
        Headless.Settle(window);

        Assert.Contains((window, OverlayWindowKind.StatusBar), windows.Configured);
        Assert.False(window.ShowActivated);
        Assert.False(window.ShowInTaskbar);
        Assert.True(window.Topmost);
        Assert.InRange(window.Position.X + window.Bounds.Width, 0, area.Right + 1);
        Assert.InRange(window.Position.Y + window.Bounds.Height, 0, area.Bottom + 1);

        // The bar and the one card.
        Assert.Equal(2, windows.Clickable[window]!.Count);

        viewModel.Update([], Now, string.Empty, notice: null);
        Headless.Settle(window);
        Assert.Single(windows.Clickable[window]!);
        window.Close();
    });

    [Fact]
    public Task ARightClickOnACard_OffersToPutItAway() => Headless.RunAsync(async () =>
    {
        var windows = new FakeWindowSystem();
        var (window, viewModel) = CreateStatusBar(windows);
        window.Reveal();
        Headless.Settle(window);
        var card = Headless.Shown<Grid>(window).Single(grid => grid.Classes.Contains("card"));

        Headless.Click(window, card, MouseButton.Right);
        Assert.True(window.Menu.IsOpen);

        var entry = ((Control)window.Menu.Child!).GetVisualDescendants().OfType<Button>()
            .Single(button => button.Content as string == "Mute for 1 hour");
        entry.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        for (var attempt = 0; attempt < 200 && viewModel.Alerts.Count > 0; attempt++)
        {
            await Task.Delay(10);
            Headless.Settle(window);
        }

        Assert.False(window.Menu.IsOpen);
        Assert.Empty(viewModel.Alerts);
        Assert.NotNull(Assert.Single(viewModel.HiddenAlerts).Value);
        window.Close();
    });

    [Fact]
    public Task DraggingTheHandle_MovesTheBarWithThePointerOfTheScreen() => Headless.RunAsync(() =>
    {
        var windows = new FakeWindowSystem { Pointer = new PixelPoint(500, 300) };
        var (window, _) = CreateStatusBar(windows);
        (double X, double Y)? moved = null;
        window.BarMoved += (_, position) => moved = position;
        window.SetWorkingArea(new PixelRect(0, 0, 1000, 600));
        window.SetPosition(0.5, 0.5);
        window.Reveal();
        Headless.Settle(window);
        var grip = window.FindControl<Border>("Grip")!;
        var middle = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;
        var before = BarOnScreen(window);

        window.MouseDown(middle, MouseButton.Left);
        windows.Pointer = new PixelPoint(400, 200);
        window.MouseMove(middle + new Point(1, 1), RawInputModifiers.LeftMouseButton);
        window.MouseUp(middle, MouseButton.Left);
        Headless.Settle(window);

        Assert.NotNull(moved);
        Assert.True(moved.Value.X < 0.5 && moved.Value.Y < 0.5);
        var after = BarOnScreen(window);
        Assert.InRange(before.X - after.X, 98, 102);
        Assert.InRange(before.Y - after.Y, 98, 102);
        window.Close();
    });

    [Fact]
    public Task ThePanel_ClosesWithEscapeAndResetsItsWidthOnADoubleClickOnItsEdge() => Headless.RunAsync(async () =>
    {
        var windows = new FakeWindowSystem();
        var window = new PanelWindow(windows) { DataContext = CreatePanel() };
        var dismissed = 0;
        var committed = 0;
        var requested = new List<double?>();
        window.Dismissed += (_, _) => dismissed++;
        window.WidthRequested += (_, width) => requested.Add(width);
        window.WidthCommitted += (_, _) => committed++;

        window.MoveToBounds(new PixelRect(300, 0, 700, 600));
        window.Open();
        await ArrivedAsync(window);
        Assert.Contains((window, OverlayWindowKind.Panel), windows.Configured);
        Assert.Contains(window, windows.Activated);
        Assert.Equal(new PixelPoint(300, 0), window.Position);
        Assert.Equal(700, window.Width, 0.1);

        Headless.Press(window, Key.Escape, PhysicalKey.Escape);
        Assert.Equal(1, dismissed);

        var thumb = window.FindControl<Thumb>("ResizeThumb")!;
        Headless.Click(window, thumb);
        Headless.Click(window, thumb);
        Assert.Equal([null], requested);
        Assert.True(committed >= 1);

        window.Dismiss(animated: false);
        Assert.False(window.IsVisible);
        window.Close();
    });

    [Fact]
    public Task ATabOfTheRail_CanBeDraggedToAnotherPlace() => Headless.RunAsync(async () =>
    {
        var panel = CreatePanel();
        var window = new PanelWindow { DataContext = panel };
        var ordered = 0;
        panel.OrderChanged += (_, _) => ordered++;
        window.MoveToBounds(new PixelRect(0, 0, 700, 600));
        window.Open();
        await ArrivedAsync(window);
        var rail = window.FindControl<ItemsControl>("Rail")!;
        Point Middle(int index)
        {
            var container = rail.ContainerFromIndex(index)!;
            return container.TranslatePoint(new Point(container.Bounds.Width / 2, container.Bounds.Height / 2), window)!.Value;
        }

        var target = Middle(1);
        window.MouseDown(Middle(0), MouseButton.Left);
        window.MouseMove(target, RawInputModifiers.LeftMouseButton);
        window.MouseUp(target, MouseButton.Left);
        Headless.Settle(window);

        Assert.Equal(["two", "one"], panel.Widgets.Select(widget => widget.Id));
        Assert.Equal(1, ordered);
        Assert.Equal("one", panel.SelectedWidget?.Id);
        window.Close();
    });

    [Fact]
    public Task TheActionSearch_IsWorkedWithTheKeyboard() => Headless.RunAsync(() =>
    {
        var ran = new List<string>();
        var viewModel = new ActionPaletteViewModel([Action("first", "Restart container", ran), Action("second", "Open settings", ran)], []);
        var windows = new FakeWindowSystem();
        var window = new ActionPaletteWindow(viewModel, windows);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Open();
        Headless.Settle(window);
        Assert.Contains(window, windows.Activated);
        Assert.Single(windows.Clickable[window]!);

        Headless.Press(window, Key.Down, PhysicalKey.ArrowDown);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Headless.Settle();

        Assert.Equal(["second"], ran);
        Assert.True(closed);
    });

    [Fact]
    public Task Escape_ClosesTheActionSearch() => Headless.RunAsync(() =>
    {
        var window = new ActionPaletteWindow(new ActionPaletteViewModel([], []), new FakeWindowSystem());
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Open();
        Headless.Settle(window);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Headless.Settle();

        Assert.True(closed);
    });

    [Fact]
    public Task TheHotkeyField_RecordsACombination() => Headless.RunAsync(() =>
    {
        var box = new HotkeyBox { Hotkey = "Ctrl+Alt+M" };
        var started = 0;
        var stopped = 0;
        box.RecordingStarted += (_, _) => started++;
        box.RecordingStopped += (_, _) => stopped++;
        var window = new Window { Content = box, Width = 300, Height = 100 };
        window.Show();
        box.Focus();
        Headless.Settle(window);

        Headless.Press(window, Key.Enter, PhysicalKey.Enter);
        Assert.True(box.IsRecording);
        window.KeyPress(Key.LWin, RawInputModifiers.None, PhysicalKey.MetaLeft, null);
        Assert.Equal("Meta+…", box.DisplayText);
        window.KeyRelease(Key.LWin, RawInputModifiers.Meta, PhysicalKey.MetaLeft, null);
        Headless.Press(window, Key.J, PhysicalKey.J, RawInputModifiers.Control | RawInputModifiers.Alt);

        Assert.False(box.IsRecording);
        Assert.Equal("Ctrl+Alt+J", box.Hotkey);

        Headless.Press(window, Key.Enter, PhysicalKey.Enter);
        Headless.Press(window, Key.Escape, PhysicalKey.Escape);
        Assert.Equal("Ctrl+Alt+J", box.Hotkey);
        Assert.Equal((2, 2), (started, stopped));

        box.Hotkey = "Win+K";
        Assert.Equal("Meta+K", box.DisplayText);
        box.Hotkey = string.Empty;
        Assert.Equal("Not set", box.DisplayText);
        window.Close();
    });

    private static Point BarOnScreen(StatusBarWindow window) =>
        window.FindControl<Button>("Bar")!.TranslatePoint(default, window)!.Value + new Point(window.Position.X, window.Position.Y);

    // The panel slides in; until it has arrived the pointer would miss what is on it.
    private static async Task ArrivedAsync(PanelWindow window)
    {
        var root = window.FindControl<Control>("PanelRoot")!;
        for (var attempt = 0; attempt < 500 && (root.Opacity < 1 || root.RenderTransform is TranslateTransform { X: not 0 }); attempt++)
        {
            await Task.Delay(10);
            Headless.Settle(window);
        }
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

    private static (StatusBarWindow Window, StatusBarViewModel ViewModel) CreateStatusBar(IWindowSystem windows)
    {
        var viewModel = new StatusBarViewModel();
        viewModel.Update(
            [new WidgetSnapshot(new WidgetStatus("Docker", "2/3", WidgetSeverity.Error), [new WidgetAlert(WidgetSeverity.Error, "api stopped", "exit 1", Now)], WidgetId: "docker")],
            Now,
            "Meta+M",
            notice: null);
        return (new StatusBarWindow(windows) { DataContext = viewModel }, viewModel);
    }

    private static PanelViewModel CreatePanel()
    {
        var panel = new PanelViewModel();
        panel.AddWidget(new WidgetEntryViewModel("one", "One", "1"));
        panel.AddWidget(new WidgetEntryViewModel("two", "Two", "2"));
        return panel;
    }
}

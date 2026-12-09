using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Meerkat.Abstractions;
using Meerkat.App.Overlay;
using Meerkat.Platform;

namespace Meerkat.Views.Tests;

public class StatusBarWindowTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly PixelRect WorkingArea = new(0, 0, 1920, 1040);

    [Fact]
    public Task Bar_ShowsAChipForEveryEntry_AndNoCardsWhileAllIsWell() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Ok));

        var texts = window.All<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
        Assert.Contains("Docker", texts);
        Assert.Contains("Git", texts);
        Assert.False(window.FindControl<Control>("CardsPanel")!.IsVisible);
        window.Close();
    });

    [Fact]
    public Task Chip_OpensThePageOfItsWidget_AndTheBarBesideItThePanelAsItWas() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Ok));
        var viewModel = (StatusBarViewModel)window.DataContext!;
        var asked = new List<string?>();
        viewModel.WidgetRequested += (_, widgetId) => asked.Add(widgetId);
        viewModel.PanelToggleRequested += (_, _) => asked.Add("toggle");

        var git = window.All<Button>().Single(button => button.Content is StatusChipViewModel { Label: "Git" });
        window.Click(git);
        Assert.Equal(["git"], asked);

        // The logo is no chip: a click there is a click on the bar.
        window.Click(window.All<MeerkatLogo>().Single());
        Assert.Equal(["git", "toggle"], asked);

        // The panel grows out of a bar of the size the bar has.
        Assert.Equal(window.FindControl<Control>("Bar")!.Bounds.Size, window.BarSize);
        window.Close();
    });

    [Fact]
    public Task Error_GetsACard_WithItsTitleAndDetail() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "1", WidgetSeverity.Error, new WidgetAlert(WidgetSeverity.Error, "api crashed", "exit code 137", Now.AddMinutes(-4))));

        var texts = window.All<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
        Assert.Contains("api crashed", texts);
        Assert.Contains("exit code 137", texts);
        window.Close();
    });

    [Fact]
    public Task Window_TakesThePointerOnlyWhereTheBarAndTheCardsAre() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "1", WidgetSeverity.Error, new WidgetAlert(WidgetSeverity.Error, "api crashed", "exit code 137", Now)));

        var bar = window.FindControl<Control>("Bar")!;
        var area = window.ClickableArea;

        // The bar and the card; the bar is narrower than the card, and beside it the window is empty.
        Assert.Equal(2, area.Count);
        Assert.Contains(area, rectangle => rectangle.Width == (int)Math.Round(bar.Bounds.Width) && rectangle.Height == (int)Math.Round(bar.Bounds.Height));
        Assert.True(bar.Bounds.Width < window.Bounds.Width);
        Assert.All(area, rectangle => Assert.True(rectangle.X >= 0 && rectangle.X + rectangle.Width <= Math.Ceiling(window.Bounds.Width)));
        window.Close();
    });

    [Fact]
    public Task Bar_IsPlacedInTheCornerItsPositionNames() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok));

        // The default: top right, with the distance the placement keeps from the edges.
        Assert.Equal(WorkingArea.Width - 16, window.Position.X + (int)Math.Round(window.Bounds.Width));
        Assert.Equal(12, window.Position.Y);

        window.SetPosition(0, 1);
        Headless.Settle();

        Assert.Equal(16, window.Position.X);
        Assert.Equal(WorkingArea.Height - 12, window.Position.Y + (int)Math.Round(window.Bounds.Height));
        window.Close();
    });

    [Fact]
    public Task TheBar_IsMovedByItsGrip_WhichHasNoTipThatCouldBeInTheWay() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok));
        var grip = window.FindControl<Border>("Grip")!;
        var moved = 0;
        window.BarMoved += (_, _) => moved++;

        // While a tip was open over the grip, the press did not reach it and the bar could not be moved.
        Assert.Null(ToolTip.GetTip(grip));

        var middle = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle, RawInputModifiers.None);
        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(middle + new Vector(-40, 0), RawInputModifiers.None);
        window.MouseUp(middle + new Vector(-40, 0), MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();

        Assert.Equal(1, moved);
        window.Close();
    });

    [Fact]
    public Task Notice_IsShownBelowTheBar() => Headless.Run(() =>
    {
        var window = Show(notice: "Update ready", Report("Docker", "4", WidgetSeverity.Ok));

        Assert.True(window.FindControl<Control>("NoticeButton")!.IsEffectivelyVisible);
        Assert.Contains("Update ready", window.All<TextBlock>().Select(text => text.Text));
        window.Close();
    });

    private static StatusBarWindow Show(params WidgetSnapshot[] reports) => Show(null, reports);

    private static StatusBarWindow Show(string? notice, params WidgetSnapshot[] reports)
    {
        var viewModel = new StatusBarViewModel();
        viewModel.Update(reports, Now, "Ctrl+Alt+Space", notice);
        var window = new StatusBarWindow(new NoOverlayWindows()) { DataContext = viewModel };
        window.SetWorkingArea(WorkingArea);
        window.Reveal();
        Headless.Settle();
        return window;
    }

    private static WidgetSnapshot Report(string label, string summary, WidgetSeverity severity, params WidgetAlert[] alerts) =>
        new(new WidgetStatus(label, summary, severity), alerts, WidgetId: label.ToLowerInvariant(), Icon: "\uE7BA");
}

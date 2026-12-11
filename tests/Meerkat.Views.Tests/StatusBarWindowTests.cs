using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.App.Overlay;
using Meerkat.Platform;

namespace Meerkat.Views.Tests;

public class StatusBarWindowTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly PixelRect WorkingArea = new(0, 0, 1920, 1040);

    [Fact]
    public Task Bar_SaysThatAllIsGood_AndShowsNoCardsWhileItIs() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Ok));

        var texts = ShownTexts(window);
        Assert.Contains("All good", texts);
        Assert.Contains("✓", texts);
        Assert.DoesNotContain("Docker", texts);
        Assert.DoesNotContain("Git", texts);
        Assert.DoesNotContain("Nothing watched", texts);

        // The chip says in words what it stands for, to who rests on it and to a screen reader.
        var count = window.FindControl<TextBlock>("FineSourcesText")!;
        Assert.Equal("2 sources OK: Docker, Git", Avalonia.Automation.AutomationProperties.GetName(count));
        Assert.Equal("2 sources OK: Docker, Git", ToolTip.GetTip(window.FindControl<Border>("FineSourcesPill")!));
        Assert.False(window.FindControl<Control>("CardsPanel")!.IsVisible);

        // It is no chip of a widget: a click on it is a click on the bar.
        var toggled = 0;
        ((StatusBarViewModel)window.DataContext!).PanelToggleRequested += (_, _) => toggled++;
        window.Click(count);
        Assert.Equal(1, toggled);
        Picture(window, "all-good");
        window.Close();
    });

    [Fact]
    public Task Bar_NamesWhatIsNotFine_AndGreenIsGone() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "30/33", WidgetSeverity.Error), Report("Git", "2", WidgetSeverity.Ok), Report("Server", "2/2", WidgetSeverity.Ok));

        var texts = ShownTexts(window);
        Assert.Contains("Docker", texts);
        Assert.Contains("30/33", texts);
        Assert.DoesNotContain("All good", texts);
        Assert.DoesNotContain("✓", texts);
        Assert.DoesNotContain("Git", texts);
        Picture(window, "problem");
        window.Close();
    });

    [Fact]
    public Task Bar_SaysThatNothingIsWatched_WithAGreyLogo() => Headless.Run(() =>
    {
        var window = Show();

        var texts = ShownTexts(window);
        Assert.Contains("Nothing watched", texts);
        Assert.DoesNotContain("All good", texts);
        Assert.True(window.All<MeerkatLogo>().Single().IsMuted);
        Picture(window, "nothing-watched");

        // As soon as a widget reports, the bar is what it is otherwise.
        ((StatusBarViewModel)window.DataContext!).Update([Report("Docker", "4", WidgetSeverity.Ok)], Now, "Ctrl+Alt+M", null);
        Headless.Settle();
        Assert.DoesNotContain("Nothing watched", ShownTexts(window));
        Assert.False(window.All<MeerkatLogo>().Single().IsMuted);
        window.Close();
    });

    [Fact]
    public Task ThePointerOnTheBar_UnfoldsIt_AndTheBarFoldsAgainOnceItLeft() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "30/33", WidgetSeverity.Error), Report("Git", "2", WidgetSeverity.Ok));
        var viewModel = (StatusBarViewModel)window.DataContext!;
        var folded = window.FindControl<Control>("Bar")!.Bounds.Width;
        var grip = window.FindControl<Border>("Grip")!;
        Assert.Equal(0.5, grip.Opacity);

        // The handle is clear at once, the sources follow after the moment the bar waits.
        window.OnPointerOnBar(true);
        Headless.Settle();
        Assert.Equal(1, grip.Opacity);
        Assert.False(viewModel.IsUnfolded);

        window.Unfold(true);
        Headless.Settle();
        var texts = ShownTexts(window);
        Assert.Contains("Git", texts);
        Assert.Contains("Docker", texts);
        Assert.DoesNotContain("All good", texts);
        Assert.True(window.FindControl<Control>("Bar")!.Bounds.Width > folded);

        // Unfolding is no reason to take the keyboard from where the user works.
        Assert.False(window.IsActive);

        window.OnPointerOnBar(false);
        window.Unfold(false);
        Headless.Settle();
        Assert.Equal(0.5, grip.Opacity);
        Assert.DoesNotContain("Git", ShownTexts(window));
        Assert.DoesNotContain("All good", ShownTexts(window));
        Assert.Equal(folded, window.FindControl<Control>("Bar")!.Bounds.Width);
        window.Close();
    });

    [Fact]
    public Task TheWindow_StaysAsItIs_WhileTheBarFoldsAndUnfolds() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "30/33", WidgetSeverity.Error), Report("Git", "2", WidgetSeverity.Ok), Report("Server", "2/2", WidgetSeverity.Ok));
        var bar = window.FindControl<Control>("Bar")!;
        var (position, size, folded) = (window.Position, window.Bounds.Size, bar.Bounds.Width);

        window.OnPointerOnBar(true);
        window.Unfold(true);
        Headless.Settle();

        // Moving the window and changing its size with every frame is what makes the movement stutter.
        Assert.True(bar.Bounds.Width > folded);
        Assert.Equal((position, size), (window.Position, window.Bounds.Size));
        Assert.Equal(bar.Bounds.Width, window.BarSize.Width);

        // The bar keeps the end that faces the edge of the screen: here the left one.
        Assert.Equal(0, bar.TranslatePoint(default, window)!.Value.X);
        window.Close();
    });

    [Fact]
    public Task TheBar_DoesNotUnfold_WithoutThePointerOnIt_NorWhileItIsMoved() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Ok));
        var viewModel = (StatusBarViewModel)window.DataContext!;

        // The moment the bar waited is over, but the pointer has left in between.
        window.OnPointerOnBar(true);
        window.OnPointerOnBar(false);
        window.Unfold(true);
        Assert.False(viewModel.IsUnfolded);

        var grip = window.FindControl<Border>("Grip")!;
        var middle = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle, RawInputModifiers.None);
        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(middle + new Vector(-40, 0), RawInputModifiers.None);
        window.Unfold(true);
        Assert.False(viewModel.IsUnfolded);

        window.MouseUp(middle + new Vector(-40, 0), MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();
        window.Close();
    });

    [Fact]
    public Task WithEverySourceAlwaysShown_TheBarIsAsItWas() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Ok));
        ((StatusBarViewModel)window.DataContext!).AlwaysShowAllSources = true;
        Headless.Settle();

        var texts = ShownTexts(window);
        Assert.Contains("Docker", texts);
        Assert.Contains("Git", texts);
        Assert.DoesNotContain("All good", texts);
        window.Close();
    });

    [Fact]
    public Task ASourceThatTurnsToAnError_BeatsOnce_UnlessTheUserWantsNothingToMove() => Headless.Run(() =>
    {
        var animations = new FakeSystemAnimations();
        var viewModel = new StatusBarViewModel();
        viewModel.Update([Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Ok)], Now, "Ctrl+Alt+Space", null);
        var window = new StatusBarWindow(new NoOverlayWindows(), animations) { DataContext = viewModel };
        window.SetWorkingArea(WorkingArea);
        window.Reveal();
        Headless.Settle();

        viewModel.Update([Report("Docker", "3/4", WidgetSeverity.Error), Report("Git", "2", WidgetSeverity.Ok)], Now, "Ctrl+Alt+Space", null);
        Headless.Settle();
        Assert.Single(window.All<Collapsing>(), chip => chip.Classes.Contains("pulse"));

        viewModel.Update([Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Ok)], Now, "Ctrl+Alt+Space", null);
        animations.AreEnabled = false;
        viewModel.Update([Report("Docker", "3/4", WidgetSeverity.Error), Report("Git", "2", WidgetSeverity.Ok)], Now, "Ctrl+Alt+Space", null);
        Headless.Settle();

        // Without movement the chip is in its place at once.
        Assert.DoesNotContain(window.All<Collapsing>(), chip => chip.Classes.Contains("pulse"));
        Assert.Contains("Docker", ShownTexts(window));
        window.Close();
    });

    [Fact]
    public Task Chip_OpensThePageOfItsWidget_AndTheBarBesideItThePanelAsItWas() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok), Report("Git", "2", WidgetSeverity.Error));
        var viewModel = (StatusBarViewModel)window.DataContext!;
        var asked = new List<string?>();
        viewModel.WidgetRequested += (_, widgetId) => asked.Add(widgetId);
        viewModel.PanelToggleRequested += (_, _) => asked.Add("toggle");

        var git = window.All<Button>().Single(button => button.Content is BarChipViewModel { Label: "Git" });
        window.Click(git);
        Assert.Equal(["git"], asked);

        // The logo is no chip of a widget: a click there is a click on the bar.
        window.Click(window.All<MeerkatLogo>().Single());
        Assert.Equal(["git", "toggle"], asked);

        // The panel grows out of the bar at its longest, which is the bar once the pointer is on it.
        Assert.True(window.BarSize.Width > window.FindControl<Control>("Bar")!.Bounds.Width);
        window.OnPointerOnBar(true);
        window.Unfold(true);
        Headless.Settle();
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
    public Task TheBar_DraggedOverTheEdgeOfItsMonitor_GoesOnToTheOneThePointerIsOn() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok));
        var second = new PixelRect(-2560, 0, 2560, 1400);
        window.WorkingAreaAt = point => point.X < 0 ? second : point.X < WorkingArea.Width ? WorkingArea : null;
        var moved = new List<(double X, double Y)>();
        window.BarMoved += (_, position) => moved.Add(position);
        var grip = window.FindControl<Border>("Grip")!;
        var bar = window.FindControl<Control>("Bar")!;
        Point Middle() => grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;

        // Within its monitor the bar stays on it, and follows the pointer at the distance it was taken at.
        window.MouseMove(Middle(), RawInputModifiers.None);
        window.MouseDown(Middle(), MouseButton.Left, RawInputModifiers.None);
        var pointer = window.PointToScreen(Middle()) + new PixelVector(-300, 200);
        window.MouseMove(Middle() + new Vector(-300, 200), RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal(WorkingArea, window.WorkingArea);
        var distance = pointer - bar.PointToScreen(default);

        // The pointer crosses to the monitor on the left: the bar is there, as far from the pointer as before.
        var across = -(pointer.X + 500);
        var from = window.PointToScreen(Middle());
        pointer += new PixelVector(across, 100);
        window.MouseMove(Middle() + new Vector(pointer.X - from.X, pointer.Y - from.Y), RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal(-500, pointer.X);
        Assert.Equal(second, window.WorkingArea);
        var now = pointer - bar.PointToScreen(default);
        Assert.InRange(now.X - distance.X, -1, 1);
        Assert.InRange(now.Y - distance.Y, -1, 1);

        // Let go, it tells where it is: fractions of the working area of the monitor it is on now.
        window.MouseUp(Middle(), MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();
        var (x, y) = Assert.Single(moved);
        Assert.InRange(x, 0.6, 0.95);
        Assert.InRange(y, 0.1, 0.4);
        Assert.Equal(second, window.WorkingArea);
        window.Close();
    });

    [Fact]
    public Task TheBar_DraggedOntoAMonitorThatIsScaledDifferently_StaysWhereThePointerTookIt() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok));
        var second = new PixelRect(-2560, 0, 2560, 1400);
        window.WorkingAreaAt = point => point.X < 0 ? second : point.X < WorkingArea.Width ? WorkingArea : null;
        var grip = window.FindControl<Border>("Grip")!;
        var bar = window.FindControl<Control>("Bar")!;
        Point Middle() => grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;

        // Far from the corner of the other monitor, where a position in the wrong units is far off.
        window.MouseMove(Middle(), RawInputModifiers.None);
        window.MouseDown(Middle(), MouseButton.Left, RawInputModifiers.None);
        var from = window.PointToScreen(Middle());
        window.MouseMove(Middle() + new Vector(-800 - from.X, 600 - from.Y), RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal(second, window.WorkingArea);
        var distance = new PixelPoint(-800, 600) - bar.PointToScreen(default);

        // The window is there now and takes the scaling of that monitor; the pointer goes on. The bar
        // is twice as large in pixels, and the pointer is on the same part of it.
        window.SetRenderScaling(2);
        Headless.Settle();
        var to = Middle() + new Vector(-50, 25);
        var pointer = window.PointToScreen(to);
        window.MouseMove(to, RawInputModifiers.None);
        Headless.Settle();

        var now = pointer - bar.PointToScreen(default);
        Assert.InRange((now.X / 2.0) - distance.X, -1, 1);
        Assert.InRange((now.Y / 2.0) - distance.Y, -1, 1);
        window.MouseUp(Middle(), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    });

    [Fact]
    public Task TheBar_StaysOnItsMonitor_WhereNothingTellsItOfAnother() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok));
        var grip = window.FindControl<Border>("Grip")!;

        var middle = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, grip.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle, RawInputModifiers.None);
        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(middle + new Vector(600, 0), RawInputModifiers.None);
        Headless.Settle();

        Assert.Equal(WorkingArea, window.WorkingArea);
        Assert.True(window.Position.X + window.Bounds.Width <= WorkingArea.Width);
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

    // What can be read in the bar: a chip that is folded away is still there, but shows nothing of itself.
    private static List<string?> ShownTexts(StatusBarWindow window) =>
        [.. window.All<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.FindAncestorOfType<Collapsing>() is not { Progress: 0 })
            .Select(text => text.Text)];

    [Fact]
    public Task TheGearOnTheBar_OpensTheSettings_AndNotThePanel() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok));
        var viewModel = (StatusBarViewModel)window.DataContext!;
        var gear = window.FindControl<Border>("Gear")!;
        var grip = window.FindControl<Border>("Grip")!;
        var (settings, panel) = (0, 0);
        viewModel.SettingsRequested += (_, _) => settings++;
        viewModel.PanelToggleRequested += (_, _) => panel++;

        // It stands right before the grip, and like it has no tip that could take the press.
        Assert.Null(ToolTip.GetTip(gear));
        var gearEnd = gear.TranslatePoint(new Point(gear.Bounds.Width, 0), window)!.Value.X;
        var gripStart = grip.TranslatePoint(default, window)!.Value.X;
        Assert.InRange(gripStart - gearEnd, 0, 4);

        // Like the grip it is always to be seen, faint, and clear while the pointer is on the bar.
        Assert.Equal(0.5, gear.Opacity);
        Assert.Equal(0.5, grip.Opacity);
        Picture(window, "gear-at-rest");
        var middle = gear.TranslatePoint(new Point(gear.Bounds.Width / 2, gear.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal(1, gear.Opacity);
        Assert.Equal(1, grip.Opacity);
        Picture(window, "gear");

        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(middle, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal((1, 0), (settings, panel));

        // A press that is dragged off the gear is taken back.
        var beside = window.FindControl<Button>("Bar")!.TranslatePoint(new Point(12, 8), window)!.Value;
        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(beside, RawInputModifiers.None);
        window.MouseUp(beside, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal((1, 0), (settings, panel));
        window.Close();
    });

    [Fact]
    public Task ThePinOnTheBar_AsksWhetherMeerkatStaysInFront_AndOpensNothing() => Headless.Run(() =>
    {
        var window = Show(Report("Docker", "4", WidgetSeverity.Ok));
        var viewModel = (StatusBarViewModel)window.DataContext!;
        var pin = window.FindControl<Border>("Pin")!;
        var gear = window.FindControl<Border>("Gear")!;
        var (toggled, settings, panel) = (0, 0, 0);
        viewModel.PinToggleRequested += (_, _) => toggled++;
        viewModel.SettingsRequested += (_, _) => settings++;
        viewModel.PanelToggleRequested += (_, _) => panel++;
        string Sign() => Assert.Single(pin.All<TextBlock>(), text => text.IsVisible).Text!;

        // It stands right before the gear, faint like it, and has no tip that could take the press.
        Assert.Null(ToolTip.GetTip(pin));
        Assert.Equal(0.5, pin.Opacity);
        var pinEnd = pin.TranslatePoint(new Point(pin.Bounds.Width, 0), window)!.Value.X;
        Assert.InRange(gear.TranslatePoint(default, window)!.Value.X - pinEnd, 0, 4);

        // In front is where Meerkat starts: the pin is in.
        Assert.True(viewModel.IsPinned);
        Assert.Equal("\uE840", Sign());
        Picture(window, "pin-in");

        var middle = pin.TranslatePoint(new Point(pin.Bounds.Width / 2, pin.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle, RawInputModifiers.None);
        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(middle, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal((1, 0, 0), (toggled, settings, panel));

        // What it shows is what it is told, and the bar is as wide as before.
        var width = window.FindControl<Button>("Bar")!.Bounds.Width;
        viewModel.IsPinned = false;
        Headless.Settle();
        Assert.Equal("\uE718", Sign());
        Assert.Equal(width, window.FindControl<Button>("Bar")!.Bounds.Width);
        Picture(window, "pin-out");

        // A press that is dragged off the pin is taken back.
        var beside = window.FindControl<Button>("Bar")!.TranslatePoint(new Point(12, 8), window)!.Value;
        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(beside, RawInputModifiers.None);
        window.MouseUp(beside, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal((1, 0, 0), (toggled, settings, panel));
        window.Close();
    });

    [Fact]
    public Task TheBar_TellsTheSystemWhetherItStaysAboveOtherWindows() => Headless.Run(() =>
    {
        var viewModel = new StatusBarViewModel();
        viewModel.Update([Report("Docker", "4", WidgetSeverity.Ok)], Now, "Ctrl+Alt+Space", null);
        var system = new NoOverlayWindows();
        var window = new StatusBarWindow(system) { DataContext = viewModel };
        window.SetWorkingArea(WorkingArea);
        window.Reveal();
        Headless.Settle();
        Assert.True(system.Above);

        window.Topmost = false;
        window.Reveal();
        Assert.False(system.Above);
        window.Close();
    });

    // Set MEERKAT_PICTURES to a folder to see what the tests see.
    private static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            Headless.Settle();
            using var file = File.Create(Path.Combine(folder, $"bar-{name}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    [Fact]
    public Task TheCardThatCountsTheHints_HasACrossUnderThePointer_WhichPutsItAwayAndOpensNothing() => Headless.Run(() =>
    {
        var hint = new WidgetAlert(WidgetSeverity.Warning, "3 images are outdated", "nginx and 2 more", Now.AddHours(-2));
        var window = Show(Report("Docker", "4", WidgetSeverity.Warning, hint));
        var viewModel = (StatusBarViewModel)window.DataContext!;
        var opened = 0;
        viewModel.WidgetRequested += (_, _) => opened++;
        viewModel.PanelToggleRequested += (_, _) => opened++;
        var card = window.FindControl<Grid>("MoreCard")!;
        var cross = window.FindControl<Button>("MoreDismiss")!;
        Assert.True(card.IsVisible);
        Assert.False(cross.IsVisible);

        var onCard = card.TranslatePoint(new Point(40, card.Bounds.Height - 10), window)!.Value;
        window.MouseMove(onCard, RawInputModifiers.None);
        Headless.Settle();
        Assert.True(cross.IsVisible);

        var onCross = cross.TranslatePoint(new Point(cross.Bounds.Width / 2, cross.Bounds.Height / 2), window)!.Value;
        window.MouseMove(onCross, RawInputModifiers.None);
        window.MouseDown(onCross, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(onCross, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();

        Assert.Null(viewModel.MoreHintsCount);
        Assert.False(card.IsVisible);
        Assert.Equal(0, opened);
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

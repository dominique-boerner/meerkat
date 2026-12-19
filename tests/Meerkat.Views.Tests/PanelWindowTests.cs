using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.App.Overlay;
using Meerkat.Platform;
using Meerkat.Tests.App;

namespace Meerkat.Views.Tests;

public class PanelWindowTests
{
    private static readonly PixelRect WorkingArea = new(0, 0, 1920, 1040);
    private static readonly Size Bar = new(300, 30);
    private static readonly Size Wanted = new(680, 640);

    [Fact]
    public Task Panel_ShowsTheChipsOfTheBarAsTabs_AndThePageOfTheSelectedOne() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers", "6/6"), Entry("Git", "pull requests", "4/5"), Entry("Notes", "page of the notes"));

        var texts = VisibleTexts(window);
        Assert.Contains("Docker", texts);
        Assert.Contains("6/6", texts);
        Assert.Contains("Git", texts);
        Assert.Contains("Notes", texts);
        Assert.Contains("containers", texts);
        Assert.Contains("header of Docker", texts);
        Assert.DoesNotContain("pull requests", texts);

        // The tabs with chips come first, as in the bar, and a click on one shows its page.
        var tabs = window.All<Button>().Where(button => button.Classes.Contains("tab")).ToList();
        Assert.Equal(["Docker", "Git", "Notes"], tabs.Select(tab => ((WidgetEntryViewModel)tab.DataContext!).Title));
        window.Click(tabs[2]);

        Assert.Same(viewModel.Widgets[2], viewModel.SelectedWidget);
        texts = VisibleTexts(window);
        Assert.Contains("page of the notes", texts);
        Assert.DoesNotContain("containers", texts);
        window.Close();
    });

    [Fact]
    public Task TabWithoutChips_ShowsABadge_OnlyWhileItsWidgetWarnsOrFails() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers", "6/6"), Entry("Notes", "page of the notes"));

        Assert.DoesNotContain(window.All<Ellipse>(), badge => badge.Classes.Contains("badge") && badge.IsEffectivelyVisible);

        viewModel.Widgets[1].Badge = WidgetSeverity.Error;
        Headless.Settle();

        Assert.Single(window.All<Ellipse>(), badge => badge.Classes.Contains("badge") && badge.IsEffectivelyVisible);
        window.Close();
    });

    [Fact]
    public Task SuspendedWidget_ShowsWhatHappened_AndOffersToRestartIt() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"));
        Assert.DoesNotContain("Widget was suspended", VisibleTexts(window));

        var restarted = false;
        viewModel.Widgets[0].Failure = new WidgetFailureViewModel("InvalidOperationException: boom", new RelayCommand(() => restarted = true), new RelayCommand(() => { }));
        Headless.Settle();

        var texts = VisibleTexts(window);
        Assert.Contains("Widget was suspended", texts);
        Assert.Contains("InvalidOperationException: boom", texts);

        var restart = window.All<Button>().Single(button => button.Content as string == "Restart widget");
        restart.Command!.Execute(null);
        Assert.True(restarted);
        window.Close();
    });

    [Fact]
    public Task WidgetThatIsSwitchedOffWhileItsTabIsSelected_LeavesThePageToTheNext_AndHasItsOwnAgainOnceItIsBack() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers", "6/6"), Entry("Git", "pull requests", "4/5"));
        var docker = viewModel.Widgets[0];

        viewModel.RemoveWidget(docker);
        Headless.Settle();

        var texts = VisibleTexts(window);
        Assert.Contains("pull requests", texts);
        Assert.Contains("header of Git", texts);
        Assert.DoesNotContain("containers", texts);

        viewModel.AddWidget(docker);
        viewModel.MoveWidget(docker, 0);
        Headless.Settle();
        window.Click(Tabs(window)[0]);

        texts = VisibleTexts(window);
        Assert.Contains("containers", texts);
        Assert.Contains("header of Docker", texts);
        Assert.DoesNotContain("pull requests", texts);
        window.Close();
    });

    [Fact]
    public Task PanelThatLostItsLastWidget_ShowsThePageOfTheOneThatComesNext() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers", "6/6"));
        var docker = viewModel.Widgets[0];

        viewModel.RemoveWidget(docker);
        Headless.Settle();

        Assert.Null(viewModel.SelectedWidget);
        Assert.DoesNotContain("containers", VisibleTexts(window));

        viewModel.AddWidget(docker);
        Headless.Settle();

        var texts = VisibleTexts(window);
        Assert.Contains("containers", texts);
        Assert.Contains("header of Docker", texts);
        window.Close();
    });

    [Fact]
    public Task WidgetThatCouldNotStart_ShowsItsPageOnceItRuns() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"), Entry("Git", "pull requests"));
        var docker = viewModel.Widgets[0];
        var (page, head) = (docker.Content, docker.HeaderContent);

        // What the shell does with a widget whose start failed, and with one that was started again.
        docker.Content = null;
        docker.HeaderContent = null;
        docker.Failure = new WidgetFailureViewModel("InvalidOperationException: boom", new RelayCommand(() => { }), new RelayCommand(() => { }));
        Headless.Settle();
        Assert.Contains("Widget was suspended", VisibleTexts(window));

        docker.Failure = null;
        docker.Content = page;
        docker.HeaderContent = head;
        Headless.Settle();

        var texts = VisibleTexts(window);
        Assert.Contains("containers", texts);
        Assert.Contains("header of Docker", texts);
        Assert.DoesNotContain("Widget was suspended", texts);

        window.Click(Tabs(window)[1]);
        Assert.Contains("pull requests", VisibleTexts(window));
        window.Close();
    });

    [Fact]
    public Task WidgetWithoutAHead_DoesNotTakeTheHeadFromTheOthers() => Headless.Run(() =>
    {
        var plain = new WidgetEntryViewModel("deploys", "Deploys", "") { Content = new TextBlock { Text = "what runs where" } };
        var (window, _, _) = Open(plain, Entry("Docker", "containers"));
        Assert.Contains("what runs where", VisibleTexts(window));

        window.Click(Tabs(window)[1]);

        var texts = VisibleTexts(window);
        Assert.Contains("containers", texts);
        Assert.Contains("header of Docker", texts);
        window.Close();
    });

    [Fact]
    public Task OpenPanel_IsWhereItsPlacementSays_AndTakesThePointerOnlyThere() => Headless.Run(() =>
    {
        var placement = Placement(1, 0);
        var (window, _, system) = Open(placement, Entry("Docker", "containers"));
        var expected = ScreenGeometry.ToPixels(placement.Window, WorkingArea, 1);

        Assert.Equal(expected.Position, window.Position);
        Assert.Equal(expected.Width, (int)window.Bounds.Width);
        Assert.Equal(expected.Height, (int)window.Bounds.Height);
        Assert.True(window.IsVisible);
        Assert.Contains(OverlayWindowKind.Panel, system.Configured);
        Assert.DoesNotContain(OverlayWindowKind.StatusBar, system.Configured);

        // The panel lies in a window that is larger than it; around it clicks reach what lies below.
        var panel = placement.Panel.Translate(-(Vector)placement.Window.TopLeft);
        Assert.Equal(panel, window.FindControl<Control>("PanelRoot")!.Bounds);
        Assert.Equal([new PixelRectangle((int)panel.X, (int)panel.Y, (int)panel.Width, (int)panel.Height)], system.Clickable);
        window.Close();
    });

    [Theory]
    [InlineData(1, 0, Dock.Top)]
    [InlineData(0, 1, Dock.Bottom)]
    public Task Head_IsAtTheEdgeTheBarWasAt(double x, double y, Dock edge) => Headless.Run(() =>
    {
        var (window, _, _) = Open(Placement(x, y), Entry("Docker", "containers", "6/6"));
        var root = window.FindControl<Control>("PanelRoot")!;
        var header = window.FindControl<Control>("Header")!;
        var top = header.TranslatePoint(default, root)!.Value.Y;

        Assert.Equal(edge, DockPanel.GetDock(header));
        if (edge == Dock.Top)
        {
            Assert.True(top < 2);
        }
        else
        {
            Assert.True(top + header.Bounds.Height > root.Bounds.Height - 2);
        }

        window.Close();
    });

    [Fact]
    public Task Escape_AsksToCloseThePanel_AndDismissHidesIt() => Headless.Run(() =>
    {
        var (window, _, _) = Open(Entry("Docker", "containers"));
        var dismissed = 0;
        window.Dismissed += (_, _) => dismissed++;

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal(1, dismissed);

        window.Dismiss(animated: false);
        Assert.False(window.IsVisible);
        window.Close();
    });

    [Fact]
    public Task HeaderButtons_AskForTheSettingsAndToClose() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"));
        var asked = new List<string>();
        viewModel.SettingsRequested += (_, _) => asked.Add("settings");
        viewModel.CloseRequested += (_, _) => asked.Add("close");

        foreach (var tip in new[] { "Settings", "Close panel" })
        {
            window.Click(window.All<Button>().Single(button => ToolTip.GetTip(button) as string == tip));
        }

        Assert.Equal(["settings", "close"], asked);
        window.Close();
    });

    [Fact]
    public Task Panel_GrowsOutOfTheBar_AndShrinksBackIntoIt() => Headless.Run(() =>
    {
        var animations = new FakeSystemAnimations();
        var placement = Placement(1, 0);
        var viewModel = new PanelViewModel();
        viewModel.AddWidget(Entry("Notes", "page of the notes"));
        var system = new NoOverlayWindows();
        var window = new PanelWindow(system, animations) { DataContext = viewModel, BarOpacity = 0.8 };
        var root = window.FindControl<Control>("PanelRoot")!;
        var body = window.FindControl<Control>("Body")!;
        var page = window.FindControl<Control>("Page")!;
        var buttons = window.FindControl<Control>("HeaderButtons")!;
        var logo = window.FindControl<MeerkatLogo>("Logo")!;
        var collapsed = 0;
        window.Collapsed += (_, _) => collapsed++;
        window.Place(placement, WorkingArea, 1);
        var bar = placement.Bar.Translate(-(Vector)placement.Window.TopLeft);
        var panel = placement.Panel.Translate(-(Vector)placement.Window.TopLeft);

        // With animations it starts as the bar: as large, where the bar is, as transparent, the animal ducked.
        window.Open();
        Assert.Equal(0, window.Progress);
        Assert.Equal(bar.Size, new Size(root.Width, root.Height));
        Assert.Equal(new Thickness(bar.X, bar.Y, 0, 0), root.Margin);
        Assert.Equal(0, page.Opacity);
        Assert.Equal(0, buttons.Opacity);
        Assert.Equal(0, logo.Raised);
        Assert.True(root.Opacity < 0.8);

        // While it moves it may be drawn anywhere in its window.
        Assert.Null(system.Clickable);

        window.Dismiss(animated: true);
        Assert.True(window.IsVisible);
        Assert.Equal(0, collapsed);
        window.Dismiss(animated: false);
        Assert.False(window.IsVisible);
        Assert.Equal(1, collapsed);

        // The setting is asked each time, so it takes effect without a restart.
        animations.AreEnabled = false;
        window.Open();
        Headless.Settle();
        Assert.Equal(1, window.Progress);
        Assert.Equal(panel, root.Bounds);
        Assert.Equal(1, page.Opacity);
        Assert.Equal(1, buttons.Opacity);
        Assert.Null(page.RenderTransform);
        Assert.Equal(1, logo.Raised);
        Assert.Equal(1, root.Opacity);

        // The page has the size it has in the open panel and lies below the head.
        Assert.Equal(panel.Width - 2, body.Bounds.Width);
        Assert.Equal(panel.Height - 2 - window.FindControl<Control>("Header")!.Bounds.Height, body.Bounds.Height);

        window.Dismiss(animated: true);
        Assert.False(window.IsVisible);
        Assert.Equal(2, collapsed);
        Assert.Equal(0, window.Progress);
        window.Close();
    });

    [Fact]
    public Task Panel_ArrivesPictureByPicture_AndAChangeOfMindOnTheWayIsFollowed() => Headless.Run(() =>
    {
        var system = new NoOverlayWindows();
        var viewModel = new PanelViewModel();
        viewModel.AddWidget(Entry("Docker", "containers", "6/6"));
        viewModel.AddWidget(Entry("Notes", "page of the notes"));
        var pictures = new Pictures();
        var window = new PanelWindow(system, new FakeSystemAnimations()) { DataContext = viewModel, NextPicture = pictures.Ask };
        var page = window.FindControl<Control>("Page")!;
        var buttons = window.FindControl<Control>("HeaderButtons")!;
        var collapsed = 0;
        window.Collapsed += (_, _) => collapsed++;
        window.Place(Placement(1, 0), WorkingArea, 1);

        // On the way the buttons of the head are there before the page is.
        window.Open();
        var sawTheButtonsFirst = false;
        pictures.DrawUntil(() =>
        {
            sawTheButtonsFirst |= buttons.Opacity > 0 && page.Opacity == 0;
            return system.Clickable is not null && page.Opacity == 1;
        });
        Assert.True(sawTheButtonsFirst);
        Assert.Equal(1, window.Progress, precision: 2);

        // Closed and opened again before it is gone: it turns round where it is and never disappears.
        window.Dismiss(animated: true);
        pictures.DrawUntil(() => window.Progress < 0.8);
        Assert.True(window.Progress > 0);
        window.Open();
        pictures.DrawUntil(() => system.Clickable is not null);
        Assert.True(window.IsVisible);
        Assert.Equal(0, collapsed);

        window.Dismiss(animated: true);
        pictures.DrawUntil(() => !window.IsVisible);
        Assert.Equal(1, collapsed);
        Assert.Equal(0, window.Progress);
        window.Close();
    });

    [Fact]
    public Task MarkOfTheSelectedTab_IsAroundItsChip_AndTravelsToTheTabThatIsChosen() => Headless.Run(() =>
    {
        var system = new NoOverlayWindows();
        var animations = new FakeSystemAnimations { AreEnabled = false };
        var viewModel = new PanelViewModel();
        viewModel.AddWidget(Entry("Docker", "containers", "6/6"));
        viewModel.AddWidget(Entry("Git", "pull requests", "4/5"));
        viewModel.AddWidget(Entry("Notes", "page of the notes"));
        var pictures = new Pictures();
        var window = new PanelWindow(system, animations) { DataContext = viewModel, NextPicture = pictures.Ask };
        window.Place(Placement(1, 0), WorkingArea, 1);
        window.Open();
        Headless.Settle();
        var header = window.FindControl<Control>("Header")!;
        var mark = window.FindControl<Control>("Selection")!;
        var tabs = window.All<Button>().Where(button => button.Classes.Contains("tab")).ToList();
        Rect Chip(int index) => new Rect(tabs[index].TranslatePoint(default, header)!.Value, tabs[index].Bounds.Size).Deflate(new Thickness(2, 0));

        // In a panel that opens, the mark is where it belongs at once.
        Assert.True(mark.IsVisible);
        Assert.Equal(1, mark.Opacity);
        Assert.Equal(Chip(0), mark.Bounds);

        // Chosen in the open panel, another tab is travelled to: the front edge ahead, so the mark stretches.
        animations.AreEnabled = true;
        viewModel.SelectCommand.Execute(viewModel.Widgets[2]);
        var widest = 0.0;
        pictures.DrawUntil(() =>
        {
            widest = Math.Max(widest, mark.Bounds.Width);
            return mark.Bounds == Chip(2);
        });
        Assert.True(widest > Math.Max(Chip(0).Width, Chip(2).Width));

        // Without animations it is there at once, as before.
        animations.AreEnabled = false;
        viewModel.SelectCommand.Execute(viewModel.Widgets[1]);
        Headless.Settle();
        Assert.Equal(Chip(1), mark.Bounds);
        window.Close();
    });

    [Fact]
    public Task DraggingATabSideways_MovesItToThePlaceOfTheTabItIsDroppedOn() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers", "6/6"), Entry("Git", "pull requests", "4/5"), Entry("Notes", "page of the notes"));
        var orderChanges = 0;
        viewModel.OrderChanged += (_, _) => orderChanges++;
        var tabs = window.All<Button>().Where(button => button.Classes.Contains("tab")).ToList();
        var from = window.Middle(tabs[0]);
        var to = window.Middle(tabs[1]);

        window.MouseMove(from, RawInputModifiers.None);
        window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(from.X + 10, from.Y), RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Assert.True(viewModel.Widgets[1].IsDragging);
        window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();

        Assert.Equal(["git", "docker", "notes"], viewModel.Widgets.Select(widget => widget.Id));
        Assert.Equal(1, orderChanges);
        Assert.DoesNotContain(viewModel.Widgets, widget => widget.IsDragging);

        // The drag did not end in a click: the page that was shown still is.
        Assert.Equal("docker", viewModel.SelectedWidget!.Id);
        window.Close();
    });

    [Theory]
    [InlineData(0, 616)]
    [InlineData(1, 616)]
    [InlineData(0, 520)]
    [InlineData(1, 520)]
    public Task TabsThatFindNoRoomInOneRow_GoOnInTheNext_AndAllCanBeChosen(double y, double width) => Headless.Run(() =>
    {
        var placement = PanelPlacement.Compute(1, y, ScreenGeometry.ToUnits(WorkingArea, 1), Bar, new Size(width, 640), minimumHeight: 360, gap: EdgeGap.Standard);
        var (window, viewModel, _) = Open(placement, ManyEntries());
        var root = window.FindControl<Control>("PanelRoot")!;
        var header = window.FindControl<Control>("Header")!;
        var buttons = window.FindControl<Control>("HeaderButtons")!;
        var logo = window.FindControl<Control>("Logo")!;
        var mark = window.FindControl<Control>("Selection")!;
        var tabs = Tabs(window);
        Rect In(Control control, Visual of) => new(control.TranslatePoint(default, of)!.Value, control.Bounds.Size);

        Assert.Equal(viewModel.Widgets.Count, tabs.Count);
        var rows = tabs.Select(tab => In(tab, root).Y).Distinct().Order().ToList();
        Assert.True(rows.Count > 1);

        // All of them are in the panel and none is under the buttons, which stay in the row the bar was.
        var inside = new Rect(root.Bounds.Size);
        foreach (var tab in tabs)
        {
            Assert.True(inside.Contains(In(tab, root)), $"{((WidgetEntryViewModel)tab.DataContext!).Title} is outside the panel.");
            Assert.False(In(tab, root).Intersects(In(buttons, root)));
        }

        var first = In(tabs[0], root).Y;
        Assert.Equal(y == 0 ? rows[0] : rows[^1], first);
        Assert.InRange(In(buttons, root).Center.Y - In(tabs[0], root).Center.Y, -1, 1);
        Assert.InRange(In(logo, root).Center.Y - In(tabs[0], root).Center.Y, -1, 1);

        // The page takes what the head leaves.
        Assert.Equal(placement.Panel.Height - 2 - header.Bounds.Height, window.FindControl<Control>("Body")!.Bounds.Height);

        foreach (var tab in tabs)
        {
            window.Click(tab);
            Assert.Same(tab.DataContext, viewModel.SelectedWidget);
            Assert.Equal(In(tab, header).Deflate(new Thickness(2, 0)), mark.Bounds);
        }

        window.Close();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public Task ChipsOfAnotherRow_StartInOneRow_AsTheBarHasThem(double y) => Headless.Run(() =>
    {
        var entries = Enumerable.Range(1, 9).Select(number => Entry($"Widget {number}", "page", $"{number}/9")).ToArray();
        var placement = PanelPlacement.Compute(1, y, ScreenGeometry.ToUnits(WorkingArea, 1), Bar, new Size(520, 640), minimumHeight: 360, gap: EdgeGap.Standard);
        var viewModel = new PanelViewModel();
        foreach (var entry in entries)
        {
            viewModel.AddWidget(entry);
        }

        var animations = new FakeSystemAnimations { AreEnabled = false };

        // No picture is drawn here, so the panel stays where it starts however long the machine takes.
        var window = new PanelWindow(new NoOverlayWindows(), animations) { DataContext = viewModel, NextPicture = new Pictures().Ask };
        window.Place(placement, WorkingArea, 1);
        window.Open();
        Headless.Settle();
        var root = window.FindControl<Control>("PanelRoot")!;
        var tabs = Tabs(window);
        List<Point> Corners() => tabs.Select(tab => tab.TranslatePoint(default, root)!.Value).ToList();
        Assert.True(Corners().Select(corner => corner.Y).Distinct().Count() > 1);

        // The panel as it starts: laid out, with no picture of the way drawn yet.
        window.Dismiss(animated: false);
        animations.AreEnabled = true;
        window.Open();
        Headless.Settle(window);
        Assert.Equal(0, window.Progress);

        var corners = Corners();
        Assert.Single(corners.Select(corner => Math.Round(corner.Y)).Distinct());
        Assert.InRange(corners[0].Y, 0, placement.Bar.Height - tabs[0].Bounds.Height);
        for (var index = 1; index < tabs.Count; index++)
        {
            Assert.Equal(corners[index - 1].X + tabs[index - 1].Bounds.Width, corners[index].X, precision: 3);
        }

        window.Close();
    });

    [Fact]
    public Task DraggingATabToAnotherRow_MovesItThere_ButNotAmongTheTabsOfTheOtherKind() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(PanelPlacement.Compute(1, 0, ScreenGeometry.ToUnits(WorkingArea, 1), Bar, new Size(520, 640), minimumHeight: 360, gap: EdgeGap.Standard), ManyEntries());
        var tabs = Tabs(window);
        var from = window.Middle(tabs[^1]);
        var firstPlain = tabs.First(tab => !((WidgetEntryViewModel)tab.DataContext!).HasStatus);
        var to = window.Middle(firstPlain);
        Assert.NotEqual(from.Y, to.Y);
        var dragged = (WidgetEntryViewModel)tabs[^1].DataContext!;
        var place = viewModel.Widgets.IndexOf((WidgetEntryViewModel)firstPlain.DataContext!);
        var withChips = window.Middle(tabs[0]);

        window.MouseMove(from, RawInputModifiers.None);
        window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(withChips, RawInputModifiers.LeftMouseButton);
        Assert.True(dragged.IsDragging);
        Assert.Same(dragged, viewModel.Widgets[^1]);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();

        Assert.Equal(place, viewModel.Widgets.IndexOf(dragged));
        Assert.False(dragged.IsDragging);
        window.Close();
    });

    [Fact]
    public Task Tab_TakesTheChipsOfItsWidget_OnceThereAreAny() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Notes", "page of the notes"), Entry("Docker", "containers"));
        Assert.DoesNotContain("6/6", VisibleTexts(window));

        viewModel.Widgets[1].SetChips([new StatusChipViewModel("Docker", "6/6", WidgetSeverity.Ok, WidgetId: "docker")]);
        Headless.Settle();

        Assert.Contains("6/6", VisibleTexts(window));
        Assert.Equal(["Docker", "Notes"], Tabs(window).Select(tab => ((WidgetEntryViewModel)tab.DataContext!).Title));
        window.Close();
    });

    [Fact]
    public Task DraggingTheFreeCorner_AsksForTheSizeThatFollowsThePointer() => Headless.Run(() =>
    {
        // Top right: the panel keeps its right and its top edge, so its free corner is the bottom left one.
        var (window, _, _) = Open(Entry("Docker", "containers"));
        var requested = new List<Size?>();
        var committed = 0;
        window.SizeRequested += (_, size) => requested.Add(size);
        window.SizeCommitted += (_, _) => committed++;
        var corner = window.Middle(window.FindControl<Thumb>("ResizeThumb")!);

        window.MouseMove(corner, RawInputModifiers.None);
        window.MouseDown(corner, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(corner.X - 50, corner.Y + 40), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(corner.X - 50, corner.Y + 40), MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();

        Assert.Equal(new Size(Wanted.Width + 50, Wanted.Height + 40), requested[^1]);
        Assert.Equal(1, committed);
        window.Close();
    });

    [Fact]
    public Task APanelInFullScreen_FillsTheWorkingArea_AndHasNoCornerToDrag() => Headless.Run(() =>
    {
        var placement = PanelPlacement.FillArea(1, 0, ScreenGeometry.ToUnits(WorkingArea, 1), Bar, EdgeGap.Standard);
        var (window, _, _) = Open(placement, Entry("Docker", "containers"));

        Assert.Equal(WorkingArea, ScreenGeometry.ToPixels(placement.Window, WorkingArea, 1));
        Assert.Equal(WorkingArea.Width, (int)window.Bounds.Width);
        Assert.Equal(WorkingArea.Height, (int)window.Bounds.Height);
        Assert.False(window.FindControl<Thumb>("ResizeThumb")!.IsVisible);

        // Back on a tab of the size the user chose, the corner is there again.
        window.Place(Placement(1, 0), WorkingArea, 1);
        Assert.True(window.FindControl<Thumb>("ResizeThumb")!.IsVisible);
        window.Close();
    });

    [Fact]
    public Task APanelOverTheFullHeight_IsAsHighAsTheWorkingArea_AndKeepsTheCornerForItsWidth() => Headless.Run(() =>
    {
        var placement = Placement(1, 0).OverFullHeight(EdgeGap.Standard);
        var (window, _, _) = Open(placement, Entry("Docker", "containers"));

        Assert.Equal(WorkingArea.Height - (2 * EdgeGap.Standard.Vertical), placement.Panel.Height);
        Assert.Equal(WorkingArea.Height, (int)window.Bounds.Height);
        Assert.True(window.FindControl<Thumb>("ResizeThumb")!.IsVisible);
        window.Close();
    });

    [Fact]
    public Task DraggingTheHandleInTheHead_AsksToMoveWithThePointer_AndAClickOnItAsksNothing() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"));
        var (started, committed, closed) = (0, 0, 0);
        var requested = new List<PixelPoint>();
        window.MoveStarted += (_, _) => started++;
        window.MoveRequested += (_, cursor) => requested.Add(cursor);
        window.MoveCommitted += (_, _) => committed++;
        viewModel.CloseRequested += (_, _) => closed++;
        var grip = window.FindControl<Border>("Grip")!;
        Assert.True(window.CanBeMoved);
        Assert.Null(ToolTip.GetTip(grip));
        var handle = window.Middle(grip);

        // A press that goes nowhere moves nothing.
        window.MouseMove(handle, RawInputModifiers.None);
        window.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(handle, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal((1, 0, 0), (started, requested.Count, committed));

        var to = new Point(handle.X - 60, handle.Y + 30);
        window.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
        Headless.Settle();

        Assert.Equal((2, 1), (started, committed));
        Assert.Equal(window.PointToScreen(to), requested[^1]);
        Assert.Equal(0, closed);

        // A panel that hangs below the icon in the menu bar has no handle.
        window.CanBeMoved = false;
        Assert.False(grip.IsVisible);
        window.Close();
    });

    /// <summary>
    /// The pictures of the screen, drawn when a test says so and a sixtieth of a second apart. With the
    /// real ones a movement takes the steps the machine has time for: a slow one draws few pictures far
    /// apart, and a test that looks at what is on the way sees something else each time.
    /// </summary>
    private sealed class Pictures
    {
        private static readonly TimeSpan Apart = TimeSpan.FromSeconds(1.0 / 60);

        // A movement takes a few hundred milliseconds; this is ten seconds of it.
        private const int Most = 600;

        private readonly List<Action<TimeSpan>> _asked = [];
        private TimeSpan _time;

        /// <summary>What a window asks for the next picture with.</summary>
        public void Ask(Action<TimeSpan> callback) => _asked.Add(callback);

        /// <summary>Draws pictures until something is the case.</summary>
        public void DrawUntil(Func<bool> until)
        {
            for (var drawn = 0; !until(); drawn++)
            {
                Assert.True(drawn < Most, "The panel did not get there.");
                Assert.True(_asked.Count > 0, "Nothing moves, so no picture would change anything.");
                Draw();
            }
        }

        private void Draw()
        {
            _time += Apart;
            var asked = _asked.ToList();
            _asked.Clear();
            foreach (var callback in asked)
            {
                callback(_time);
            }

            Headless.Settle();
        }
    }

    // Why an installation failed takes a sentence or two: cut off after the first words it would say nothing.
    [Fact]
    public Task TheCardOfAnUpdate_SaysAllOfIt_OverAsManyLinesAsItTakes() => Headless.Run(async () =>
    {
        using var updates = new UpdateTestContext(installsRelease: true);
        updates.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await updates.Service.CheckAsync(userInitiated: false);
        updates.Installer.InstallFailure = new InvalidOperationException("The new app is signed by ZZZZZ99999, the one that runs by ABCDE12345. It was not installed.");
        updates.ViewModel.RestartAndInstallCommand.Execute(null);

        var viewModel = new PanelViewModel { Update = updates.ViewModel };
        viewModel.AddWidget(Entry("Docker", "containers", "6/6"));
        var window = new PanelWindow(new NoOverlayWindows(), new FakeSystemAnimations { AreEnabled = false }) { DataContext = viewModel };
        window.Place(Placement(1, 0), WorkingArea, 1);
        window.Open();
        Headless.Settle();

        var said = window.All<TextBlock>().Single(text => text.IsEffectivelyVisible && text.Text == updates.ViewModel.CardSubtitle);
        Assert.Contains("ZZZZZ99999", said.Text, StringComparison.Ordinal);
        Assert.True(said.TextLayout.TextLines.Count > 1);
        Assert.DoesNotContain(said.TextLayout.TextLines, line => line.HasCollapsed);
    });

    private static List<Button> Tabs(PanelWindow window) =>
        window.All<Button>().Where(button => button.Classes.Contains("tab")).ToList();

    // More widgets than one row has room for, of both kinds.
    private static WidgetEntryViewModel[] ManyEntries() =>
    [
        Entry("Docker", "containers", "6/6"), Entry("Git", "pull requests", "4/5"), Entry("Server", "machines", "3/4"),
        Entry("Services", "checks", "8/8"), Entry("Printer", "print", "idle"), Entry("Backup", "last run", "ok"),
        Entry("Notes", "page of the notes"), Entry("Wake on LAN", "machines to wake"), Entry("Streaming", "games"),
        Entry("Boot entries", "boot"), Entry("Duties", "what is due"), Entry("Infrastructure", "map"),
        Entry("Rollout", "rollout"),
    ];

    private static PanelPlacement Placement(double x, double y) =>
        PanelPlacement.Compute(x, y, ScreenGeometry.ToUnits(WorkingArea, 1), Bar, Wanted, minimumHeight: 360, gap: EdgeGap.Standard);

    private static (PanelWindow Window, PanelViewModel ViewModel, NoOverlayWindows System) Open(params WidgetEntryViewModel[] entries) =>
        Open(Placement(1, 0), entries);

    // Without animations, so that the panel is open at once and can be used as a user finds it.
    private static (PanelWindow Window, PanelViewModel ViewModel, NoOverlayWindows System) Open(PanelPlacement placement, params WidgetEntryViewModel[] entries)
    {
        var viewModel = new PanelViewModel();
        foreach (var entry in entries)
        {
            viewModel.AddWidget(entry);
        }

        var system = new NoOverlayWindows();
        var window = new PanelWindow(system, new FakeSystemAnimations { AreEnabled = false }) { DataContext = viewModel };
        window.Place(placement, WorkingArea, 1);
        window.Open();
        Headless.Settle();
        return (window, viewModel, system);
    }

    private static WidgetEntryViewModel Entry(string title, string page, string? summary = null)
    {
        var entry = new WidgetEntryViewModel(title.ToLowerInvariant(), title, "")
        {
            Content = new TextBlock { Text = page },
            HeaderContent = new TextBlock { Text = $"header of {title}" },
        };
        if (summary is not null)
        {
            entry.SetChips([new StatusChipViewModel(title, summary, WidgetSeverity.Ok, WidgetId: entry.Id)]);
        }

        return entry;
    }

    private static List<string?> VisibleTexts(PanelWindow window) =>
        window.All<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
}

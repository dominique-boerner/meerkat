using Meerkat.Abstractions;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

public class ShellViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StatusBar_ShowsOnlyChipsWhileEverythingIsCalm()
    {
        var statusBar = new StatusBarViewModel();

        statusBar.Update(
            [
                new WidgetSnapshot(new WidgetStatus("Docker", "6/6", WidgetSeverity.Ok), []),
                new WidgetSnapshot(new WidgetStatus("Pipelines", "5/5", WidgetSeverity.Ok), []),
                new WidgetSnapshot(null, []),
            ],
            Now,
            "Ctrl+Alt+M",
            notice: null);

        Assert.Equal(
            [new StatusChipViewModel("Docker", "6/6", WidgetSeverity.Ok), new StatusChipViewModel("Pipelines", "5/5", WidgetSeverity.Ok)],
            statusBar.Chips);
        Assert.Empty(statusBar.Alerts);
        Assert.False(statusBar.HasAlerts);
        Assert.Null(statusBar.MoreHintsCount);
        Assert.Null(statusBar.Notice);
    }

    [Fact]
    public void StatusBar_OffersOnACardWhatItsAlertOffers()
    {
        var statusBar = new StatusBarViewModel();
        var requested = new List<AlertCardViewModel>();
        statusBar.ActionRequested += (_, card) => requested.Add(card);
        var start = new WidgetAlertAction("Start", "start-container", "local/aaa");

        statusBar.Update(
            [
                new WidgetSnapshot(
                    new WidgetStatus("Docker", "1/2", WidgetSeverity.Error),
                    [
                        new WidgetAlert(WidgetSeverity.Error, "db crashed", "Exit code 1", Now.AddMinutes(-1)) { Action = start },
                        new WidgetAlert(WidgetSeverity.Error, "Docker daemon is not running", "Ubuntu-24.04", Now.AddMinutes(-2)),
                    ],
                    WidgetId: "docker"),
            ],
            Now,
            "Ctrl+Alt+M",
            notice: null);

        Assert.Equal([null, start], statusBar.Alerts.Select(card => card.Action));
        Assert.Equal([false, true], statusBar.Alerts.Select(card => card.HasAction));

        // A card without an offer has no button, and asking all the same does nothing.
        statusBar.RunAlertActionCommand.Execute(statusBar.Alerts[0]);
        statusBar.RunAlertActionCommand.Execute(statusBar.Alerts[1]);

        Assert.Equal(("docker", start), (Assert.Single(requested).WidgetId, requested[0].Action));
    }

    [Fact]
    public void StatusBar_ShowsErrorsAsCardsAndOnlyCountsWarnings()
    {
        var statusBar = new StatusBarViewModel();

        statusBar.Update(
            [
                new WidgetSnapshot(
                    new WidgetStatus("Docker", "0/6", WidgetSeverity.Error),
                    [new WidgetAlert(WidgetSeverity.Error, "Docker daemon is not running", "Ubuntu-24.04", Now.AddMinutes(-1))]),
                new WidgetSnapshot(
                    new WidgetStatus("Pipelines", "2/5", WidgetSeverity.Error),
                    [
                        new WidgetAlert(WidgetSeverity.Warning, "2 reviews waiting for you", "!12 · !13", Now.AddHours(-3)),
                        new WidgetAlert(WidgetSeverity.Error, "3 pipelines failed", "shop-core (2) · shop-portal (1)", Now.AddMinutes(-4)),
                    ]),
            ],
            Now,
            "Ctrl+Alt+M",
            "Update 1.3.0 ready");

        // Oldest problem first: it is the most likely cause of the ones that followed.
        Assert.Equal(
            [
                new AlertCardViewModel("3 pipelines failed", "shop-core (2) · shop-portal (1)", "4 min ago", Key: "|3 pipelines failed", Icon: "\uE7BA"),
                new AlertCardViewModel("Docker daemon is not running", "Ubuntu-24.04", "1 min ago", Key: "|Docker daemon is not running", Icon: "\uE7BA"),
            ],
            statusBar.Alerts);
        Assert.Equal("+1", statusBar.MoreHintsCount);
        Assert.Equal("more hint – only in the panel", statusBar.MoreHintsText);
        Assert.True(statusBar.HasAlerts);
        Assert.Equal("Details (Ctrl+Alt+M)", statusBar.DetailsToolTip);
        Assert.Equal("Update 1.3.0 ready", statusBar.Notice);
    }

    [Fact]
    public void StatusBar_ShowsTheCardsWidgetsKeepInView()
    {
        var statusBar = new StatusBarViewModel();
        var card = new WidgetStatusCard("Tasks · 1 of 2 done", [new WidgetStatusCardLine("Review", IsDone: true), new WidgetStatusCardLine("Check mapping")]);

        statusBar.Update([new WidgetSnapshot(null, [], card, "notes"), new WidgetSnapshot(null, [])], Now, "Ctrl+Alt+M", notice: null);
        Assert.Equal([new StatusCardViewModel(card, "notes")], statusBar.Cards);

        // A widget without status and alerts shows nothing but its card.
        Assert.Empty(statusBar.Chips);
        Assert.False(statusBar.HasAlerts);

        statusBar.Update([new WidgetSnapshot(null, [])], Now, "Ctrl+Alt+M", notice: null);
        Assert.Empty(statusBar.Cards);
    }

    [Fact]
    public void StatusBar_AsksForThePageOfTheWidgetBehindAClickedCard()
    {
        var statusBar = new StatusBarViewModel();
        statusBar.Update(
            [
                new WidgetSnapshot(
                    new WidgetStatus("Pipelines", "5/6", WidgetSeverity.Error),
                    [new WidgetAlert(WidgetSeverity.Error, "1 workflow run failed", "main", Now.AddMinutes(-4))],
                    WidgetId: "git"),
            ],
            Now,
            "Ctrl+Alt+M",
            notice: null);
        var requested = new List<string?>();
        var toggles = 0;
        statusBar.WidgetRequested += (_, widgetId) => requested.Add(widgetId);
        statusBar.PanelToggleRequested += (_, _) => toggles++;

        statusBar.OpenWidgetCommand.Execute(statusBar.Alerts[0].WidgetId);
        statusBar.OpenWidgetCommand.Execute(null);
        statusBar.TogglePanelCommand.Execute(null);

        Assert.Equal(["git", null], requested);
        Assert.Equal(1, toggles);
    }

    [Fact]
    public void StatusBar_LimitsTheNumberOfCards()
    {
        var statusBar = new StatusBarViewModel();
        var alerts = Enumerable.Range(1, 5)
            .Select(index => new WidgetAlert(WidgetSeverity.Error, $"Problem {index}", string.Empty, Now.AddMinutes(-index)))
            .ToList();

        statusBar.Update([new WidgetSnapshot(new WidgetStatus("Server", "0/5", WidgetSeverity.Error), alerts)], Now, "Ctrl+Alt+M", null);

        Assert.Equal(StatusBarViewModel.MaxAlertCards, statusBar.Alerts.Count);
        Assert.Equal("+2", statusBar.MoreHintsCount);
        Assert.Equal("more – see the panel", statusBar.MoreHintsText);
    }

    [Theory]
    [InlineData(20, "just now")]
    [InlineData(240, "4 min ago")]
    [InlineData(7200, "2 h ago")]
    [InlineData(259200, "3 d ago")]
    public void StatusBar_FormatsAges(double seconds, string expected)
    {
        Assert.Equal(expected, StatusBarViewModel.FormatAge(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Panel_SelectsTheFirstWidgetAndFollowsTheUser()
    {
        var panel = new PanelViewModel();
        var docker = new WidgetEntryViewModel("docker", "Docker", "D");
        var git = new WidgetEntryViewModel("git", "Git", "G");

        panel.AddWidget(docker);
        panel.AddWidget(git);
        Assert.Same(docker, panel.SelectedWidget);

        panel.SelectCommand.Execute(git);
        Assert.Same(git, panel.SelectedWidget);
        Assert.False(docker.IsSelected);
        Assert.True(git.IsSelected);

        // Disabling the selected widget must not leave the panel empty.
        panel.RemoveWidget(git);
        Assert.Same(docker, panel.SelectedWidget);
        Assert.True(docker.IsSelected);
    }

    [Fact]
    public void Chip_KnowsTheWidgetItSpeaksFor()
    {
        var statusBar = new StatusBarViewModel();
        statusBar.Update(
            [
                new WidgetSnapshot(new WidgetStatus("Docker", "6/6", WidgetSeverity.Ok), [], WidgetId: "docker", AdditionalStatuses: [new WidgetStatus("Images", "2", WidgetSeverity.Warning)]),
                new WidgetSnapshot(new WidgetStatus("Pipelines", "4/5", WidgetSeverity.Error), [], WidgetId: "git"),
            ],
            Now,
            "Ctrl+Alt+M",
            notice: null);

        Assert.Equal(["docker", "docker", "git"], statusBar.Chips.Select(chip => chip.WidgetId));
    }

    [Fact]
    public void Panel_ShowsTheTabsWithChipsFirst_AsTheStatusBarDoes()
    {
        var panel = new PanelViewModel();
        var notes = new WidgetEntryViewModel("notes", "Notes", "N");
        var docker = new WidgetEntryViewModel("docker", "Docker", "D");
        var git = new WidgetEntryViewModel("git", "Git", "G");
        panel.AddWidget(notes);
        panel.AddWidget(docker);
        panel.AddWidget(git);

        // Before a widget reported, no tab has chips.
        Assert.Empty(panel.StatusTabs);
        Assert.Equal([notes, docker, git], panel.PlainTabs);
        Assert.False(panel.HasBothKindsOfTabs);

        docker.SetChips([new StatusChipViewModel("Docker", "6/6", WidgetSeverity.Ok, WidgetId: "docker")]);
        git.SetChips([new StatusChipViewModel("Pipelines", "4/5", WidgetSeverity.Error, WidgetId: "git")]);

        Assert.Equal([docker, git], panel.StatusTabs);
        Assert.Equal([notes], panel.PlainTabs);
        Assert.True(panel.HasBothKindsOfTabs);

        // Chips that say the same leave the tab alone.
        var chips = docker.Chips;
        docker.SetChips([new StatusChipViewModel("Docker", "6/6", WidgetSeverity.Ok, WidgetId: "docker")]);
        Assert.Same(chips, docker.Chips);

        // A tab takes the place of the one it is dragged onto, among all widgets.
        Assert.True(panel.MoveWidget(git, docker));
        Assert.Equal([git, docker], panel.StatusTabs);
        Assert.Equal(["notes", "git", "docker"], panel.Widgets.Select(widget => widget.Id));

        // A widget that stops reporting moves to the tabs without chips, one that is switched off leaves.
        docker.SetChips([]);
        Assert.Equal([git], panel.StatusTabs);
        Assert.Equal([notes, docker], panel.PlainTabs);

        panel.RemoveWidget(git);
        Assert.Empty(panel.StatusTabs);
        Assert.False(panel.HasBothKindsOfTabs);
    }

    [Fact]
    public void Panel_MovesTabsAndAnnouncesTheNewOrderOnlyWhenAsked()
    {
        var panel = new PanelViewModel();
        var docker = new WidgetEntryViewModel("docker", "Docker", "D");
        var git = new WidgetEntryViewModel("git", "Git", "G");
        var notes = new WidgetEntryViewModel("notes", "Notes", "N");
        panel.AddWidget(docker);
        panel.AddWidget(git);
        panel.AddWidget(notes);
        var orderChanges = 0;
        panel.OrderChanged += (_, _) => orderChanges++;

        Assert.True(panel.MoveWidget(notes, 0));
        Assert.False(panel.MoveWidget(notes, 0));
        Assert.True(panel.MoveWidget(docker, 99));
        Assert.False(panel.MoveWidget(new WidgetEntryViewModel("other", "Other", "O"), 0));

        Assert.Equal(["notes", "git", "docker"], panel.Widgets.Select(widget => widget.Id));

        // Moving does not change which widget is shown, and nothing is saved while the drag is going on.
        Assert.Same(docker, panel.SelectedWidget);
        Assert.Equal(0, orderChanges);

        panel.CommitOrder();
        Assert.Equal(1, orderChanges);
    }

    [Fact]
    public void Panel_RaisesCloseAndSettingsRequests()
    {
        var panel = new PanelViewModel();
        var closed = 0;
        var settingsRequested = 0;
        panel.CloseRequested += (_, _) => closed++;
        panel.SettingsRequested += (_, _) => settingsRequested++;

        panel.CloseCommand.Execute(null);
        panel.OpenSettingsCommand.Execute(null);

        Assert.Equal(1, closed);
        Assert.Equal(1, settingsRequested);
    }
}

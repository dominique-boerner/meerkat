using Meerkat.Abstractions;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

/// <summary>Cards of the status bar can be put away without losing sight of what they stood for.</summary>
public sealed class StatusBarDismissTests
{
    private const string FailedRunKey = "git|1 workflow run failed";

    private static readonly DateTimeOffset Now = new(2026, 11, 28, 14, 0, 0, TimeSpan.Zero);

    private static readonly WidgetAlert FailedRun = new(WidgetSeverity.Error, "1 workflow run failed", "shop · main · OSV-Scan", Now.AddDays(-4));
    private static readonly WidgetAlert Vulnerabilities = new(WidgetSeverity.Error, "8 critical vulnerabilities in 11 images", "perl-base and 4 more", Now.AddHours(-1), Icon: "shield");

    private readonly StatusBarViewModel _statusBar = new();
    private int _changes;

    public StatusBarDismissTests() => _statusBar.HiddenAlertsChanged += (_, _) => _changes++;

    [Fact]
    public void ACardSaysWhatItIsAboutWithItsIcon()
    {
        Update(Git(FailedRun), Docker(Vulnerabilities), new WidgetSnapshot(null, [FailedRun]));

        // The alert's own icon wins over that of its widget; without either a general sign is shown.
        Assert.Equal(["git-icon", "shield", ""], _statusBar.Alerts.OrderBy(card => card.WidgetId is null).ThenByDescending(card => card.WidgetId).Select(card => card.Icon));
    }

    [Fact]
    public void ADismissedCard_LeavesTheBarAndItsChipTurnsIntoAnOutline()
    {
        Update(Git(FailedRun), Docker(Vulnerabilities));
        Assert.All(_statusBar.Chips, chip => Assert.False(chip.IsAcknowledged));

        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts.Single(card => card.WidgetId == "git"));

        Assert.Equal(["8 critical vulnerabilities in 11 images"], _statusBar.Alerts.Select(card => card.Title));
        Assert.Null(_statusBar.MoreHintsCount);
        Assert.Equal([FailedRunKey], _statusBar.HiddenAlerts.Keys);
        Assert.Null(_statusBar.HiddenAlerts[FailedRunKey]);
        Assert.Equal(1, _changes);

        // Still red, because the problem is still there, but known: only the chips of that widget, and only the troubled ones.
        var git = _statusBar.Chips.Single(chip => chip.Label == "Workflow runs");
        Assert.Equal((WidgetSeverity.Error, true), (git.Severity, git.IsAcknowledged));
        Assert.Equal([false, false], _statusBar.Chips.Where(chip => chip.Label != "Workflow runs").Select(chip => chip.IsAcknowledged));

        // The next refresh, with the same alert and another detail, does not bring the card back.
        Update(Git(FailedRun with { Detail = "shop · main · OSV-Scan · retried" }), Docker(Vulnerabilities));
        Assert.Single(_statusBar.Alerts);
    }

    [Fact]
    public void AChipWithSeveralCards_IsOnlyKnownOnceAllOfThemArePutAway()
    {
        var second = FailedRun with { Title = "Token expires tomorrow" };
        Update(Git(FailedRun, second));

        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts[0]);
        Assert.False(_statusBar.Chips.Single().IsAcknowledged);

        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts[0]);
        Assert.True(_statusBar.Chips.Single().IsAcknowledged);
    }

    [Fact]
    public void ADismissedCard_ReturnsWhenItsAlertHasSomethingNewToSay()
    {
        Update(Git(FailedRun));
        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts.Single());
        Assert.Empty(_statusBar.Alerts);

        Update(Git(FailedRun with { Title = "2 workflow runs failed" }));

        Assert.Equal("2 workflow runs failed", _statusBar.Alerts.Single().Title);
        Assert.False(_statusBar.Chips.Single().IsAcknowledged);

        // What it said before is over and forgotten.
        Assert.Empty(_statusBar.HiddenAlerts);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void AnAlertThatWasOver_ShowsAgainWhenItComesBack()
    {
        Update(Git(FailedRun));
        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts.Single());

        Update(Git());
        Assert.Empty(_statusBar.HiddenAlerts);

        Update(Git(FailedRun));
        Assert.Single(_statusBar.Alerts);
    }

    [Fact]
    public void AMutedCard_ReturnsWhenItsTimeIsUp()
    {
        Update(Git(FailedRun));
        _statusBar.MuteAlertForAnHourCommand.Execute(_statusBar.Alerts.Single());
        Assert.Equal(Now.AddHours(1), _statusBar.HiddenAlerts[FailedRunKey]);

        _statusBar.Update([Git(FailedRun)], Now.AddMinutes(59), "Ctrl+Alt+M", null);
        Assert.Empty(_statusBar.Alerts);

        _statusBar.Update([Git(FailedRun)], Now.AddMinutes(60), "Ctrl+Alt+M", null);
        Assert.Single(_statusBar.Alerts);
        Assert.Empty(_statusBar.HiddenAlerts);

        // "Until tomorrow" ends with the day.
        _statusBar.MuteAlertUntilTomorrowCommand.Execute(_statusBar.Alerts.Single());
        Assert.Equal(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero), _statusBar.HiddenAlerts[FailedRunKey]);
    }

    [Fact]
    public void TheMenuOfACard_AlsoOpensItsWidget()
    {
        string? requested = null;
        _statusBar.WidgetRequested += (_, widgetId) => requested = widgetId;
        Update(Docker(Vulnerabilities));

        _statusBar.OpenAlertCommand.Execute(_statusBar.Alerts.Single());

        Assert.Equal("docker", requested);
    }

    [Fact]
    public void WhatWasPutAwayBefore_SurvivesARestartUntilTheWidgetHasReported()
    {
        _statusBar.SetHiddenAlerts(new Dictionary<string, DateTimeOffset?> { [FailedRunKey] = null, ["docker|something old"] = null });

        // Right after the start no widget has anything to say yet; that is no reason to forget.
        Update(new WidgetSnapshot(null, [], WidgetId: "git"), new WidgetSnapshot(null, [], WidgetId: "docker"));
        Assert.Equal(2, _statusBar.HiddenAlerts.Count);
        Assert.Equal(0, _changes);

        Update(Git(FailedRun), Docker(Vulnerabilities));

        Assert.Equal(["8 critical vulnerabilities in 11 images"], _statusBar.Alerts.Select(card => card.Title));
        Assert.Equal([FailedRunKey], _statusBar.HiddenAlerts.Keys);
    }

    [Fact]
    public void PuttingAwayAllCards_AlsoTakesThoseThatFoundNoRoomBelowTheBar()
    {
        // Nothing was reported yet, so there is nothing to put away.
        Assert.Equal(0, _statusBar.DismissAllAlerts());
        Assert.Equal(0, _changes);

        var many = Enumerable.Range(1, 8).Select(number => FailedRun with { Title = $"Run {number} failed" }).ToArray();
        Update(Git(many), Docker(Vulnerabilities));
        var shown = _statusBar.Alerts.Count;
        Assert.True(shown < 9);

        var dismissed = _statusBar.DismissAllAlerts();

        // Counted by what was waiting, not by what was visible: otherwise the hidden ones would move up at once.
        Assert.Equal(9, dismissed);
        Assert.Empty(_statusBar.Alerts);
        Assert.Null(_statusBar.MoreHintsCount);
        Assert.Equal(9, _statusBar.HiddenAlerts.Count);
        Assert.Equal(1, _changes);
        Assert.All(_statusBar.Chips.Where(chip => chip.Severity != WidgetSeverity.Ok), chip => Assert.True(chip.IsAcknowledged));

        // Asked again, there is nothing left, and nobody is told of a change that was none.
        Assert.Equal(0, _statusBar.DismissAllAlerts());
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void PuttingAwayAllCards_LeavesAloneWhatWasNeverACard()
    {
        // A plain warning only colours its chip; there is no card to put away for it.
        var hint = new WidgetAlert(WidgetSeverity.Warning, "Disk 82 % full", "build-01", Now);
        Update(Git(hint));
        Assert.Empty(_statusBar.Alerts);

        Assert.Equal(0, _statusBar.DismissAllAlerts());
        Assert.Empty(_statusBar.HiddenAlerts);
        Assert.False(_statusBar.Chips.Single().IsAcknowledged);
    }

    [Fact]
    public void TheCardThatCountsTheHints_CanBePutAway_AndReturnsOnlyWithNews()
    {
        var outdated = new WidgetAlert(WidgetSeverity.Warning, "3 images are outdated", "nginx and 2 more", Now.AddHours(-2));
        var stale = new WidgetAlert(WidgetSeverity.Warning, "2 branches are stale", "shop", Now.AddDays(-1));
        Update(Git(FailedRun, stale), Docker(outdated));
        Assert.Equal("+2", _statusBar.MoreHintsCount);

        _statusBar.DismissMoreHintsCommand.Execute(null);

        // The hints are put away, the card of the error is not, and the chips are as they were: a hint has no card to acknowledge.
        Assert.Null(_statusBar.MoreHintsCount);
        Assert.Equal(["1 workflow run failed"], _statusBar.Alerts.Select(card => card.Title));
        Assert.Equal(["docker|3 images are outdated", "git|2 branches are stale"], _statusBar.HiddenAlerts.Keys.Order());
        Assert.All(_statusBar.Chips, chip => Assert.False(chip.IsAcknowledged));
        Assert.Equal(1, _changes);

        // The same hints again: nothing to say. Asked again, nothing happens and nobody is told.
        Update(Git(FailedRun, stale), Docker(outdated));
        Assert.Null(_statusBar.MoreHintsCount);
        _statusBar.DismissMoreHintsCommand.Execute(null);
        Assert.Equal(1, _changes);

        // A new hint is news, and it alone is counted.
        var full = new WidgetAlert(WidgetSeverity.Warning, "Disk is 91 % full", "/var/lib/docker", Now);
        Update(Git(FailedRun, stale), Docker(outdated, full));
        Assert.Equal("+1", _statusBar.MoreHintsCount);

        // A hint that is over is forgotten, and counted again should it come back.
        Update(Git(FailedRun), Docker(outdated, full));
        Update(Git(FailedRun, stale), Docker(outdated, full));
        Assert.Equal("+2", _statusBar.MoreHintsCount);
    }

    [Fact]
    public void PutAway_TheCardOfTheRestTakesTheErrorsItCountedWithIt()
    {
        var many = Enumerable.Range(1, 8).Select(number => FailedRun with { Title = $"Run {number} failed" }).ToArray();
        Update(Git(many));
        var shown = _statusBar.Alerts.Select(card => card.Title).ToList();
        Assert.Equal($"+{8 - shown.Count}", _statusBar.MoreHintsCount);

        _statusBar.DismissMoreHintsCommand.Execute(null);

        // The cards that are shown stay; what was only counted does not move up when one of them goes.
        Assert.Null(_statusBar.MoreHintsCount);
        Assert.Equal(shown, _statusBar.Alerts.Select(card => card.Title));
        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts[0]);
        Assert.Equal(shown.Skip(1), _statusBar.Alerts.Select(card => card.Title));
        Assert.Null(_statusBar.MoreHintsCount);
    }

    private void Update(params WidgetSnapshot[] reports) => _statusBar.Update(reports, Now, "Ctrl+Alt+M", notice: null);

    private static WidgetSnapshot Git(params WidgetAlert[] alerts) =>
        new(new WidgetStatus("Workflow runs", "5/6", alerts.Length > 0 ? WidgetSeverity.Error : WidgetSeverity.Ok), alerts, WidgetId: "git", Icon: "git-icon");

    private static WidgetSnapshot Docker(params WidgetAlert[] alerts) => new(
        new WidgetStatus("Docker", "17/19", WidgetSeverity.Ok),
        alerts,
        WidgetId: "docker",
        AdditionalStatuses: [new WidgetStatus("Images", "6/17", WidgetSeverity.Error)],
        Icon: "docker-icon");
}

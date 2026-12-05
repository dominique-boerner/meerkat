using Meerkat.Abstractions;
using Meerkat.App.Overlay;
using Meerkat.Platform;

namespace Meerkat.Tests.App;

/// <summary>What Meerkat itself has to tell is shown below the status bar, like what the widgets tell.</summary>
public sealed class ShellAlertsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 14, 0, 0, TimeSpan.Zero);

    private readonly StatusBarViewModel _statusBar = new();

    [Fact]
    public void AShortcutThatIsTaken_GetsACardThatNamesIt()
    {
        var alert = ShellAlerts.ForShortcuts(["Ctrl+Alt+M"], Now);

        Update(alert);

        var card = Assert.Single(_statusBar.Alerts);
        Assert.Equal("Ctrl+Alt+M could not be registered", card.Title);
        Assert.Equal("Another application may already be using it. Choose another combination in the settings.", card.Detail);
        Assert.Equal((WidgetSeverity.Warning, StatusBarViewModel.ShellId), (card.Severity, card.WidgetId));
    }

    [Fact]
    public void SeveralShortcuts_ShareOneCard()
    {
        var alert = ShellAlerts.ForShortcuts(["Ctrl+Alt+M", "Ctrl+Alt+H"], Now);

        Assert.Equal("Ctrl+Alt+M and Ctrl+Alt+H could not be registered", alert?.Title);
        Assert.StartsWith("Another application may already be using them.", alert?.Detail);
    }

    [Fact]
    public void WhereTheSystemAssignsTheKeys_TheCardSpeaksOfTheDesktopAndNotOfAnotherApplication()
    {
        var one = ShellAlerts.ForShortcuts(["Ctrl+Alt+M"], Now, ShortcutAssignment.BySystem);
        var two = ShellAlerts.ForShortcuts(["Ctrl+Alt+M", "Ctrl+Alt+H"], Now, ShortcutAssignment.BySystem);

        Assert.Equal("Ctrl+Alt+M is not assigned", one?.Title);
        Assert.Equal("Your desktop gave it no keys, or it offers no global shortcuts to applications. Its settings are where keys are assigned.", one?.Detail);
        Assert.Equal("Ctrl+Alt+M and Ctrl+Alt+H are not assigned", two?.Title);
        Assert.StartsWith("Your desktop gave them no keys", two?.Detail);
    }

    [Fact]
    public void TheSettings_SayTheSameAsTheCard()
    {
        Assert.Null(ShortcutTexts.Warning([], ShortcutAssignment.ByApplication));
        Assert.Null(ShortcutTexts.Warning([], ShortcutAssignment.BySystem));
        Assert.Equal(
            "Ctrl+Alt+M could not be registered; another application may already be using it.",
            ShortcutTexts.Warning(["Ctrl+Alt+M"], ShortcutAssignment.ByApplication));
        Assert.Equal(
            "Ctrl+Alt+M and Ctrl+Alt+H are not assigned: your desktop gave them no keys, or it offers no global shortcuts to applications.",
            ShortcutTexts.Warning(["Ctrl+Alt+M", "Ctrl+Alt+H"], ShortcutAssignment.BySystem));
    }

    [Fact]
    public void HowAShortcutIsChanged_IsToldForWhoDecidesAboutTheKeys()
    {
        Assert.StartsWith("Click a field and press the new key combination.", ShortcutTexts.Info(ShortcutAssignment.ByApplication));
        Assert.StartsWith("Your desktop hands out the global shortcuts", ShortcutTexts.Info(ShortcutAssignment.BySystem));
        Assert.DoesNotContain("Click a field", ShortcutTexts.Info(ShortcutAssignment.BySystem));
    }

    [Fact]
    public void PluginsThatDoNotWork_AreNamed()
    {
        Assert.Equal("The plugin Briefing does not work", ShellAlerts.ForPlugins(["Briefing"], Now)?.Title);

        var several = ShellAlerts.ForPlugins(["Briefing", "Log hints"], Now);
        Assert.Equal("2 plugins do not work", several?.Title);
        Assert.Equal("Briefing, Log hints. The settings tell why.", several?.Detail);
    }

    [Fact]
    public void WithNothingWrong_ThereIsNoCard()
    {
        Assert.Null(ShellAlerts.ForShortcuts([], Now));
        Assert.Null(ShellAlerts.ForPlugins([], Now));

        Update();

        Assert.Empty(_statusBar.Alerts);
        Assert.Empty(_statusBar.Chips);
    }

    [Fact]
    public void ACardThatWasPutAway_StaysAwayUntilItHasSomethingElseToSay()
    {
        Update(ShellAlerts.ForShortcuts(["Ctrl+Alt+M"], Now));
        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts.Single());

        Update(ShellAlerts.ForShortcuts(["Ctrl+Alt+M"], Now));
        Assert.Empty(_statusBar.Alerts);

        Update(ShellAlerts.ForShortcuts(["Ctrl+Alt+H"], Now));
        Assert.Equal("Ctrl+Alt+H could not be registered", Assert.Single(_statusBar.Alerts).Title);
    }

    // The shell reports nothing when all is well, unlike a widget, which still has its status. What it
    // said before must be forgotten all the same, or a card that was put away would never be shown again.
    [Fact]
    public void ACardThatWasPutAway_ReturnsWhenItsReasonCameBack()
    {
        Update(ShellAlerts.ForShortcuts(["Ctrl+Alt+M"], Now));
        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts.Single());

        Update();
        Assert.Empty(_statusBar.HiddenAlerts);

        Update(ShellAlerts.ForShortcuts(["Ctrl+Alt+M"], Now));
        Assert.Single(_statusBar.Alerts);
    }

    private void Update(params WidgetAlert?[] alerts) => _statusBar.Update(
        [new WidgetSnapshot(null, [.. alerts.OfType<WidgetAlert>()], WidgetId: StatusBarViewModel.ShellId)],
        Now,
        "Ctrl+Alt+M",
        notice: null);
}

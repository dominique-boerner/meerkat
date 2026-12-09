using Meerkat.Abstractions;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

/// <summary>What the icon of Meerkat tells: whether a widget reports an error.</summary>
public sealed class StatusBarBrokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);

    private static readonly WidgetAlert FailedRun = new(WidgetSeverity.Error, "1 workflow run failed", "shop · main · OSV-Scan", Now.AddHours(-1));
    private static readonly WidgetAlert DiskAlmostFull = new(WidgetSeverity.Warning, "Disk almost full", "92 % used", Now.AddHours(-1));

    private readonly StatusBarViewModel _statusBar = new();

    [Fact]
    public void NothingIsBroken_WhileNoWidgetReportsAnError()
    {
        Update(Widget(WidgetSeverity.Ok));
        Assert.False(_statusBar.IsBroken);

        // A warning is worth knowing, but nothing is broken, also where it has a card of its own.
        Update(Widget(WidgetSeverity.Warning, DiskAlmostFull with { Prominent = true }));
        Assert.Single(_statusBar.Alerts);
        Assert.False(_statusBar.IsBroken);
    }

    [Fact]
    public void SomethingIsBroken_ForAsLongAsAChipSaysSo()
    {
        Update(Widget(WidgetSeverity.Error));
        Assert.True(_statusBar.IsBroken);

        Update(Widget(WidgetSeverity.Ok));
        Assert.False(_statusBar.IsBroken);
    }

    [Fact]
    public void AnErrorWithoutAChip_IsBrokenAsWell()
    {
        // What the shell itself reports has no chip.
        Update(Widget(WidgetSeverity.Ok), new WidgetSnapshot(null, [FailedRun], WidgetId: StatusBarViewModel.ShellId));

        Assert.True(_statusBar.IsBroken);
    }

    [Fact]
    public void ACardThatWasPutAway_ChangesNothingAboutWhatIsBroken()
    {
        Update(Widget(WidgetSeverity.Error, FailedRun));

        _statusBar.DismissAlertCommand.Execute(_statusBar.Alerts.Single());

        // The card is gone, the problem is not: the chip keeps its colour, and so does the icon.
        Assert.Empty(_statusBar.Alerts);
        Assert.True(_statusBar.IsBroken);
    }

    private void Update(params WidgetSnapshot[] reports) => _statusBar.Update(reports, Now, "Ctrl+Alt+M", notice: null);

    private static WidgetSnapshot Widget(WidgetSeverity severity, params WidgetAlert[] alerts) =>
        new(new WidgetStatus("Workflow runs", "5/6", severity), alerts, WidgetId: "git");
}

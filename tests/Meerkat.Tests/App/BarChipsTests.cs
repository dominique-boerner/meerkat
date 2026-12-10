using Meerkat.Abstractions;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

/// <summary>The folded status bar names what is not fine, and says that all is good only while it is.</summary>
public sealed class BarChipsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AllFine_IsOneChipThatSaysSo()
    {
        var content = Arrange(Ok("Docker"), Ok("Runs"), Ok("Server"), Ok("Services"));

        Assert.Empty(content.Shown);
        Assert.Equal(new BarSummary(4, "All good", "4 sources OK: Docker, Runs, Server, Services"), content.Summary);
    }

    [Fact]
    public void AnError_HasItsChip_AndNothingSaysThatAllIsGood()
    {
        var content = Arrange(Ok("Docker"), Source("Runs", WidgetSeverity.Error), Ok("Server"));

        Assert.Equal(["Runs"], content.Shown.Select(source => source.Label));
        Assert.Null(content.Summary);
    }

    [Fact]
    public void AWarning_TakesTheGreenAwayAsWell()
    {
        var content = Arrange(Ok("Docker"), Source("Runs", WidgetSeverity.Warning));

        Assert.Equal(["Runs"], content.Shown.Select(source => source.Label));
        Assert.Null(content.Summary);
    }

    [Fact]
    public void NoSource_IsNothingToCallGood()
    {
        var content = Arrange();

        Assert.Empty(content.Sources);
        Assert.Null(content.Summary);
    }

    [Fact]
    public void ErrorsComeFirst_ThenWarnings_ThenTheOrderOfTheWidgets()
    {
        var content = Arrange(
            Ok("Docker"), Source("Runs", WidgetSeverity.Warning), Source("Server", WidgetSeverity.Error), Ok("Services"), Source("Notes", WidgetSeverity.Error));

        Assert.Equal(["Server", "Notes", "Runs"], content.Shown.Select(source => source.Label));

        // The order is that of the unfolded bar as well, so that unfolding moves no chip.
        Assert.Equal(["Server", "Notes", "Runs", "Docker", "Services"], content.Sources.Select(source => source.Label));
    }

    [Fact]
    public void NothingFine_LeavesNoChipForWhatIsFine()
    {
        var content = Arrange(Source("Docker", WidgetSeverity.Error), Source("Runs", WidgetSeverity.Warning));

        Assert.Equal(2, content.Shown.Count);
        Assert.Null(content.Summary);
    }

    [Fact]
    public void OneFineSource_IsCountedInTheSingular()
    {
        Assert.Equal("1 source OK: Docker", Arrange(Ok("Docker")).Summary?.Description);
    }

    [Fact]
    public void Unfolded_ShowsEverySource_AndNoCount()
    {
        var content = BarChips.Arrange([Ok("Docker"), Source("Runs", WidgetSeverity.Error)], alwaysAll: false, isUnfolded: true);

        Assert.Equal(["Runs", "Docker"], content.Shown.Select(source => source.Label));
        Assert.Null(content.Summary);
    }

    [Fact]
    public void AlwaysAll_IsTheBarAsItWas_EverySourceInTheOrderOfTheWidgets()
    {
        var content = BarChips.Arrange([Ok("Docker"), Source("Runs", WidgetSeverity.Error), Ok("Server")], alwaysAll: true, isUnfolded: false);

        Assert.Equal(["Docker", "Runs", "Server"], content.Shown.Select(source => source.Label));
        Assert.Null(content.Summary);
    }

    [Fact]
    public void WhatAWidgetReportsBesideItsStatus_IsPartOfItsSource_WhileItHasSomethingToTell()
    {
        var fine = BarChips.Merge([Chip("Docker", "30/33", WidgetSeverity.Error, "docker"), Chip("Images", "31/31", WidgetSeverity.Ok, "docker"), Chip("Runs", "6/6", WidgetSeverity.Ok, "git")]);
        Assert.Equal(
            [new BarSource("docker", "Docker", "30/33", WidgetSeverity.Error, WidgetId: "docker"), new BarSource("git", "Runs", "6/6", WidgetSeverity.Ok, WidgetId: "git")],
            fine);

        // Findings in the images colour the source, though its containers all run.
        var findings = BarChips.Merge([Chip("Docker", "33/33", WidgetSeverity.Ok, "docker"), Chip("Images", "29/31", WidgetSeverity.Error, "docker")]);
        Assert.Equal([new BarSource("docker", "Docker", "33/33 · Images 29/31", WidgetSeverity.Error, WidgetId: "docker")], findings);
    }

    [Fact]
    public void EntriesNobodySpeaksFor_AreEachASource()
    {
        var sources = BarChips.Merge([Chip("Docker", "1", WidgetSeverity.Ok, null), Chip("Docker", "2", WidgetSeverity.Ok, null)]);

        Assert.Equal(2, sources.Select(source => source.Key).Distinct().Count());
    }

    [Fact]
    public void TheBar_ShowsOnlyWhatIsNotFine_UntilItIsUnfolded()
    {
        var statusBar = new StatusBarViewModel();
        statusBar.Update([Report("Docker", WidgetSeverity.Ok), Report("Runs", WidgetSeverity.Error), new WidgetSnapshot(null, [], WidgetId: "notes")], Now, "Ctrl+Alt+M", null);

        // A widget that reports no status yet is no source: it is neither shown nor counted.
        Assert.Equal([("Runs", true), ("Docker", false)], statusBar.Sources.Select(chip => (chip.Label, chip.IsShown)));
        Assert.False(statusBar.Summary.IsShown);
        Assert.False(statusBar.IsWatchingNothing);

        // What the widgets report is untouched: the panel has it as its tabs.
        Assert.Equal(["Docker", "Runs"], statusBar.Chips.Select(chip => chip.Label));

        statusBar.IsUnfolded = true;
        Assert.All(statusBar.Sources, chip => Assert.True(chip.IsShown));
        Assert.False(statusBar.Summary.IsShown);

        statusBar.IsUnfolded = false;
        statusBar.AlwaysShowAllSources = true;
        Assert.Equal([("Docker", true), ("Runs", true)], statusBar.Sources.Select(chip => (chip.Label, chip.IsShown)));
        Assert.False(statusBar.Summary.IsShown);
    }

    [Fact]
    public void ASourceThatTurnsToAnError_MovesToTheFront_AsTheChipItWas_AndBeatsOnce()
    {
        var statusBar = new StatusBarViewModel();
        statusBar.Update([Report("Docker", WidgetSeverity.Ok), Report("Runs", WidgetSeverity.Ok)], Now, "Ctrl+Alt+M", null);
        var runs = statusBar.Sources.Single(chip => chip.Label == "Runs");
        Assert.False(runs.Pulses);

        statusBar.Update([Report("Docker", WidgetSeverity.Ok), Report("Runs", WidgetSeverity.Error)], Now, "Ctrl+Alt+M", null);

        Assert.Same(runs, statusBar.Sources[0]);
        Assert.True(runs.IsShown);
        Assert.True(runs.Pulses);
        Assert.False(statusBar.Summary.IsShown);

        // Still an error at the next look: that is no news, and it does not beat again.
        statusBar.Update([Report("Docker", WidgetSeverity.Ok), Report("Runs", WidgetSeverity.Error)], Now, "Ctrl+Alt+M", null);
        Assert.True(runs.Pulses);

        statusBar.Update([Report("Docker", WidgetSeverity.Ok), Report("Runs", WidgetSeverity.Ok)], Now, "Ctrl+Alt+M", null);
        Assert.False(runs.Pulses);
        Assert.False(runs.IsShown);
        Assert.Equal(["Docker", "Runs"], statusBar.Sources.Select(chip => chip.Label));
        Assert.Equal(("All good", "2 sources OK: Docker, Runs", true), (statusBar.Summary.Text, statusBar.Summary.Description, statusBar.Summary.IsShown));
    }

    [Fact]
    public void WithNoWidgetThatReports_TheBarWatchesNothing()
    {
        var statusBar = new StatusBarViewModel();
        statusBar.Update([new WidgetSnapshot(null, [], WidgetId: "notes")], Now, "Ctrl+Alt+M", null);

        Assert.True(statusBar.IsWatchingNothing);
        Assert.False(statusBar.Summary.IsShown);

        statusBar.Update([Report("Docker", WidgetSeverity.Ok)], Now, "Ctrl+Alt+M", null);
        Assert.False(statusBar.IsWatchingNothing);
        Assert.True(statusBar.Summary.IsShown);
    }

    [Fact]
    public void ASourceThatIsAnErrorFromItsFirstReport_DoesNotBeat_AndOneThatStopsReportingIsGone()
    {
        var statusBar = new StatusBarViewModel();
        statusBar.Update([Report("Docker", WidgetSeverity.Error), Report("Runs", WidgetSeverity.Ok)], Now, "Ctrl+Alt+M", null);
        Assert.False(statusBar.Sources.Single(chip => chip.Label == "Docker").Pulses);

        statusBar.Update([Report("Runs", WidgetSeverity.Ok)], Now, "Ctrl+Alt+M", null);
        Assert.Equal(["Runs"], statusBar.Sources.Select(chip => chip.Label));
    }

    private static BarContent Arrange(params BarSource[] sources) => BarChips.Arrange(sources, alwaysAll: false, isUnfolded: false);

    private static BarSource Ok(string label) => Source(label, WidgetSeverity.Ok);

    private static BarSource Source(string label, WidgetSeverity severity) => new(label.ToLowerInvariant(), label, "1/1", severity);

    private static StatusChipViewModel Chip(string label, string summary, WidgetSeverity severity, string? widgetId) => new(label, summary, severity, WidgetId: widgetId);

    private static WidgetSnapshot Report(string label, WidgetSeverity severity) =>
        new(new WidgetStatus(label, "1/1", severity), [], WidgetId: label.ToLowerInvariant());
}

using Meerkat.Abstractions;
using Meerkat.App.Overlay;

namespace Meerkat.Tests.App;

public sealed class AlertNewsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly StatusBarViewModel _statusBar = new();
    private readonly AlertNews _news = new();

    [Fact]
    public void WhatGetsACard_IsNewsOnce()
    {
        var crashed = Error("api crashed");

        Assert.Equal(["api crashed"], Take(Now, crashed));
        Assert.Empty(Take(Now.AddMinutes(1), crashed));
        Assert.Equal(["worker crashed"], Take(Now.AddHours(2), crashed, Error("worker crashed")));
    }

    [Fact]
    public void AWarningThatGetsNoCard_IsNoNews()
    {
        var quiet = new WidgetAlert(WidgetSeverity.Warning, "Disk is filling up", "80 %", Now);
        var loud = quiet with { Title = "Disk is full", Prominent = true };

        Assert.Equal(["Disk is full"], Take(Now, quiet, loud));
    }

    // The bar shows three cards and counts the rest; without the bar nothing may get lost behind them.
    [Fact]
    public void WhatFindsNoRoomBelowTheBar_IsNewsAsWell()
    {
        var alerts = Enumerable.Range(1, 5).Select(number => Error($"api-{number} crashed")).ToArray();

        Assert.Equal(5, Take(Now, alerts).Count);
        Assert.Equal(StatusBarViewModel.MaxAlertCards, _statusBar.Alerts.Count);
    }

    [Fact]
    public void ACardThatWasPutAway_IsNoNews()
    {
        _statusBar.SetHiddenAlerts(new Dictionary<string, DateTimeOffset?>
        {
            [StatusBarViewModel.GetAlertKey("docker", Error("api crashed"))] = null,
        });

        Assert.Empty(Take(Now, Error("api crashed")));
    }

    [Fact]
    public void ACardThatComesAndGoes_IsNotToldEveryTime()
    {
        var offline = Error("nas is offline");
        Take(Now, offline);
        Take(Now.AddMinutes(1));

        Assert.Empty(Take(Now.AddMinutes(2), offline));

        Take(Now.AddMinutes(3));
        Assert.Equal(["nas is offline"], Take(Now.AddMinutes(3) + AlertNews.Quiet, offline));
    }

    // Nothing is looked at while Meerkat is hidden; what is still there afterwards was told already.
    [Fact]
    public void ACardThatStayed_IsNotNewsAfterALongPause()
    {
        var offline = Error("nas is offline");
        Take(Now, offline);

        Assert.Empty(Take(Now.AddHours(8), offline));
    }

    [Fact]
    public void ASingleCard_IsToldAsItReads()
    {
        Take(Now, Error("api crashed"));

        Assert.Equal(("api crashed", "Exit code 1"), AlertNews.Describe(_statusBar.DueCards));
    }

    [Fact]
    public void SeveralCards_AreToldInOneMessage()
    {
        Take(Now, [.. Enumerable.Range(1, 5).Select(number => Error($"api-{number} crashed"))]);

        var (title, message) = AlertNews.Describe(_statusBar.DueCards);

        Assert.Equal("5 new alerts", title);
        Assert.Equal("api-1 crashed\napi-2 crashed\napi-3 crashed\n+2 more", message);
    }

    private static WidgetAlert Error(string title) => new(WidgetSeverity.Error, title, "Exit code 1", Now);

    private List<string> Take(DateTimeOffset now, params WidgetAlert[] alerts)
    {
        _statusBar.Update([new WidgetSnapshot(null, alerts, WidgetId: "docker")], now, "Ctrl+Alt+M", null);
        return [.. _news.Take(_statusBar.DueCards, now).Select(card => card.Title)];
    }
}

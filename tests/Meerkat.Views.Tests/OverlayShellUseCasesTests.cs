using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Overlay;
using Meerkat.Platform.Remote;

namespace Meerkat.Views.Tests;

/// <summary>
/// What a user does with Meerkat, taken through the shell that puts the parts together: a widget
/// reports, the bar shows a card, the user acts on the bar, in the action search or on the panel, and
/// the settings keep what is to be kept. Each part has tests of its own; these are about the way from
/// one to the next.
/// </summary>
public sealed class OverlayShellUseCasesTests : IDisposable
{
    private readonly ShellHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public Task TheButtonOfACard_RunsTheActionOfTheWidget_OnWhatTheCardIsAbout() => Headless.Run(async () =>
    {
        var docker = new Widget("docker");
        docker.Offer("start", "Start container", "api", "db");
        docker.Raise("api crashed", new WidgetAlertAction("Start", "start", "db"));
        var shell = _host.Create(docker);
        await shell.StartAsync();

        _host.StatusBar.RunAlertActionCommand.Execute(_host.StatusBar.Alerts.Single());
        Headless.Settle();

        Assert.Equal(["start db"], docker.Ran);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task TheButtonOfACard_WhoseActionIsNoLongerOffered_OpensThePageOfTheWidget() => Headless.Run(async () =>
    {
        var git = new Widget("git");
        var docker = new Widget("docker");
        docker.Raise("api crashed", new WidgetAlertAction("Start", "start", "api"));
        var shell = _host.Create(git, docker);
        await shell.StartAsync();

        _host.StatusBar.RunAlertActionCommand.Execute(_host.StatusBar.Alerts.Single());
        Headless.Settle();

        Assert.Null(shell.ActionSearch);
        Assert.True(_host.State.IsPanelOpen);
        Assert.Equal("docker", _host.Panel.SelectedWidget?.Id);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task TheActionSearch_OffersWhatTheRunningWidgetsAndMeerkatItselfOffer() => Headless.Run(async () =>
    {
        var docker = new Widget("docker");
        docker.Offer("restart", "Restart container");
        var off = new Widget("off");
        off.Offer("never", "Never offered");
        var silent = new Widget("silent") { FailsToListActions = true };
        _host.Settings.Current.DisabledWidgets.Add(off.Id);
        var shell = _host.Create(docker, off, silent);
        await shell.StartAsync();

        shell.Run(RemoteCommand.Search);
        Headless.Settle();

        var offered = Titles(shell.ActionSearch);
        Assert.Contains("Restart container", offered);
        Assert.Contains("Open panel", offered);
        Assert.Contains("Hide status display", offered);
        Assert.Contains("Open settings", offered);

        // What is switched off offers nothing, a widget that fails to say what it offers does not keep the
        // others from being found, and without a card there is none to put away.
        Assert.DoesNotContain("Never offered", offered);
        Assert.DoesNotContain("Put all cards away", offered);
        Assert.Contains("search: open", shell.Run(RemoteCommand.Status));
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task AnActionThatWasUsed_IsRememberedAsTheLastOne_AndTheSettingsKeepIt() => Headless.Run(async () =>
    {
        var docker = new Widget("docker");
        docker.Offer("restart", "Restart container");
        docker.Offer("prune", "Prune images");
        var shell = _host.Create(docker);
        await shell.StartAsync();

        await Use(shell, "Prune images");
        await Use(shell, "Restart container");

        Assert.Equal(["prune", "restart"], docker.Ran);
        Assert.Equal(["docker/restart", "docker/prune"], _host.Settings.Current.RecentActions);
        Assert.Equal(["docker/restart", "docker/prune"], _host.Stored.RecentActions);

        // Used again, an action moves to the front and is not listed twice; no more than a few are kept.
        await Use(shell, "Prune images");
        await Use(shell, "Open panel");
        await Use(shell, "Hide status display");
        await Use(shell, "Show status display");

        Assert.Equal(ActionPaletteViewModel.MaxRecent, _host.Stored.RecentActions.Count);
        Assert.Equal("/toggle-visibility", _host.Stored.RecentActions[0]);
        Assert.Single(_host.Stored.RecentActions, key => key == "/toggle-visibility");
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task PutAllCardsAway_IsOfferedWhileThereAreCards_AndTheSettingsKeepWhatWasPutAway() => Headless.Run(async () =>
    {
        var docker = new Widget("docker");
        docker.Raise("api crashed");
        docker.Raise("db crashed");
        var shell = _host.Create(docker);
        await shell.StartAsync();
        Assert.Equal(2, _host.StatusBar.Alerts.Count);

        await Use(shell, "Put all cards away");

        Assert.Empty(_host.StatusBar.Alerts);
        Assert.Equal(2, _host.Stored.HiddenAlerts.Count);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task ACardThatWasPutAway_IsStillAwayAfterMeerkatStartedAgain() => Headless.Run(async () =>
    {
        var docker = new Widget("docker");
        docker.Raise("api crashed");
        docker.Raise("db crashed");
        var shell = _host.Create(docker);
        await shell.StartAsync();

        _host.StatusBar.DismissAlertCommand.Execute(_host.StatusBar.Alerts.Single(card => card.Title == "api crashed"));
        Headless.Settle();

        Assert.Equal(["db crashed"], _host.StatusBar.Alerts.Select(card => card.Title));
        ShellHost.Quit(shell);

        // The next start has nothing but the file of the settings to go by.
        using var next = new ShellHost();
        next.TakeFileOf(_host);
        var again = next.Create(docker);
        await again.StartAsync();

        Assert.Equal(["db crashed"], next.StatusBar.Alerts.Select(card => card.Title));
        ShellHost.Quit(again);
    });

    [Fact]
    public Task Hiding_TakesThePanelAwayAsWell_AndShowingBringsMeerkatBack() => Headless.Run(async () =>
    {
        var shell = _host.Create(new Widget("docker"));
        await shell.StartAsync();
        shell.Run(RemoteCommand.TogglePanel);
        Headless.Settle();
        Assert.Contains("panel: open", shell.Run(RemoteCommand.Status));

        shell.Run(RemoteCommand.ToggleVisibility);
        Headless.Settle();

        var hidden = shell.Run(RemoteCommand.Status);
        Assert.Contains("visible: no", hidden);
        Assert.Contains("panel: closed", hidden);
        Assert.False(_host.State.IsVisible);

        // Hidden, the action search offers to show it again.
        shell.Run(RemoteCommand.Search);
        Headless.Settle();
        Assert.Contains("Show status display", Titles(shell.ActionSearch));
        shell.ActionSearch!.Back();
        Headless.Settle();

        shell.Run(RemoteCommand.ToggleVisibility);
        Headless.Settle();

        var shown = shell.Run(RemoteCommand.Status);
        Assert.Contains("visible: yes", shown);
        Assert.Contains("panel: closed", shown);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task TheSettings_OpenOnThePageOfTheWidgetThePanelShows() => Headless.Run(async () =>
    {
        var shell = _host.Create(new Widget("git"), new Widget("docker"));
        await shell.StartAsync();

        // From the bar, with the panel closed, they open where they were left: on no widget.
        _host.StatusBar.OpenSettingsCommand.Execute(null);
        Headless.Settle();
        Assert.Contains("settings: open", shell.Run(RemoteCommand.Status));
        Assert.NotNull(shell.SettingsOnShow);
        var opened = shell.SettingsOnShow;

        shell.Run(RemoteCommand.TogglePanel);
        _host.Panel.SelectCommand.Execute(_host.Panel.Widgets.Single(entry => entry.Id == "docker"));
        Headless.Settle();
        _host.StatusBar.OpenSettingsCommand.Execute(null);
        Headless.Settle();

        // The window that is open is used again, and goes to the page.
        Assert.Same(opened, shell.SettingsOnShow);
        Assert.Equal("docker", shell.SettingsOnShow!.SelectedWidget?.Id);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task SettingsChangedInTheFile_AreFollowedWhileMeerkatRuns() => Headless.Run(async () =>
    {
        var git = new Widget("git");
        var docker = new Widget("docker");
        var shell = _host.Create(git, docker);
        await shell.StartAsync();
        Assert.Equal(["git", "docker"], _host.Panel.Widgets.Select(entry => entry.Id));
        Assert.True(_host.StatusBar.IsPinned);

        // Somebody edits the file by hand: one widget off, and Meerkat no longer in front.
        _host.EditFile(file =>
        {
            file.DisabledWidgets.Add("git");
            file.AlwaysOnTop = false;
        });
        Headless.Settle();

        Assert.Equal(["docker"], _host.Panel.Widgets.Select(entry => entry.Id));
        Assert.Equal(1, git.Stopped);
        Assert.Equal(0, docker.Stopped);
        Assert.False(_host.StatusBar.IsPinned);
        Assert.Contains("widgets: 1", shell.Run(RemoteCommand.Status));
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task TheOrderOfTheTabs_BecomesTheOrderOfTheWidgets_AndTheSettingsKeepIt() => Headless.Run(async () =>
    {
        var shell = _host.Create(new Widget("git"), new Widget("docker"), new Widget("notes"));
        await shell.StartAsync();
        Assert.Equal(["git", "docker", "notes"], _host.StatusBar.Chips.Select(chip => chip.WidgetId));

        _host.Panel.MoveWidget(_host.Panel.Widgets.Single(entry => entry.Id == "notes"), 0);
        _host.Panel.CommitOrder();
        Headless.Settle();

        Assert.Equal(["notes", "git", "docker"], _host.Stored.WidgetOrder);
        Assert.Equal(["notes", "git", "docker"], _host.StatusBar.Chips.Select(chip => chip.WidgetId));
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task WithoutTheBar_WhatIsNewIsToldByANotification_Once() => Headless.Run(async () =>
    {
        _host.Notifications.IsSupported = true;
        _host.Settings.Current.ShowStatusBar = false;
        var docker = new Widget("docker");
        var shell = _host.Create(docker);
        await shell.StartAsync();
        Assert.Contains("status-bar: none", shell.Run(RemoteCommand.Status));
        Assert.Empty(_host.Notifications.Shown);

        docker.Raise("api crashed");
        Headless.Settle();

        var told = Assert.Single(_host.Notifications.Shown);
        Assert.Contains("api crashed", told.Title + told.Message);

        // The same trouble is not told again, and an open panel shows what is new itself.
        docker.Report();
        Headless.Settle();
        shell.Run(RemoteCommand.TogglePanel);
        Headless.Settle();
        docker.Raise("db crashed");
        Headless.Settle();

        Assert.Single(_host.Notifications.Shown);
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task WhereTheSystemHasNoNotifications_TheBarStaysThoughItIsSwitchedOff() => Headless.Run(async () =>
    {
        _host.Settings.Current.ShowStatusBar = false;
        var shell = _host.Create(new Widget("docker"));
        await shell.StartAsync();

        // Nothing must go wrong without anybody hearing of it.
        Assert.DoesNotContain("status-bar: none", shell.Run(RemoteCommand.Status));
        ShellHost.Quit(shell);
    });

    [Fact]
    public Task TheCommandForAQuickNote_PressesTheHotkeyOfTheWidget_AndSaysSoWhereThatIsSwitchedOff() => Headless.Run(async () =>
    {
        var notes = new Widget("notes");
        var shell = _host.Create(notes);
        await shell.StartAsync();

        Assert.Null(shell.Run(RemoteCommand.CaptureNote));
        Assert.Equal(1, notes.QuickNotes);

        _host.EditFile(file => file.DisabledWidgets.Add("notes"));
        Headless.Settle();

        Assert.Equal("Quick note: the widget that does this is switched off.\n", shell.Run(RemoteCommand.CaptureNote));
        Assert.Equal(1, notes.QuickNotes);
        ShellHost.Quit(shell);
    });

    /// <summary>Opens the action search, finds an action by its title and takes it, as typing and Enter do.</summary>
    private static async Task Use(OverlayShell shell, string title)
    {
        shell.Run(RemoteCommand.Search);
        Headless.Settle();
        var search = shell.ActionSearch!;
        search.Query = title;
        Assert.Equal(title, Title(search.SelectedRow!));

        await search.AcceptAsync();
        Headless.Settle();

        // What ran says so and stays for a moment; the next search begins without it.
        search.Back();
        search.Back();
        Headless.Settle();
        Assert.Null(shell.ActionSearch);
    }

    private static List<string> Titles(ActionPaletteViewModel? search) => [.. search!.Rows.Select(Title)];

    private static string Title(PaletteRowViewModel row) => string.Concat(row.Title.Select(part => part.Text));

    /// <summary>A widget that reports what a test tells it to, offers actions and remembers what was asked of it.</summary>
    private sealed class Widget(string id) : IOverlayWidget
    {
        private readonly List<WidgetAlert> _alerts = [];
        private readonly List<WidgetAction> _actions = [];

        public string Id => id;

        public string Title => id;

        public Control View { get; } = new TextBlock();

        /// <summary>What was run, as "action" or "action target", in the order it was run.</summary>
        public List<string> Ran { get; } = [];

        public int Stopped { get; private set; }

        public int QuickNotes { get; private set; }

        public bool FailsToListActions { get; init; }

        public WidgetStatus? Status => new(id, _alerts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), _alerts.Count == 0 ? WidgetSeverity.Ok : WidgetSeverity.Error);

        public IReadOnlyList<WidgetAlert> Alerts => _alerts;

        public IReadOnlyList<WidgetAction> Actions => FailsToListActions ? throw new InvalidOperationException("No list today.") : _actions;

        public IReadOnlyList<WidgetHotkey> Hotkeys =>
            id == "notes" ? [new WidgetHotkey("quick-note", "Quick note", "Ctrl+Alt+N", () => QuickNotes++)] : [];

        public event EventHandler? StatusChanged;

        /// <summary>Offers an action; with targets it asks which of them it is to be applied to.</summary>
        public void Offer(string actionId, string title, params string[] targets) => _actions.Add(new WidgetAction
        {
            Id = actionId,
            Title = title,
            Targets = targets.Length == 0
                ? null
                : () => [new WidgetActionTargetGroup("Here", [.. targets.Select(target => new WidgetActionTarget(target, target))])],
            Run = (target, _) =>
            {
                Ran.Add(target is null ? actionId : $"{actionId} {target.Id}");
                return Task.FromResult(WidgetActionResult.Done);
            },
        });

        /// <summary>Reports an error, with the button its card is to have.</summary>
        public void Raise(string title, WidgetAlertAction? action = null)
        {
            _alerts.Add(new WidgetAlert(WidgetSeverity.Error, title, "Exit code 137", DateTimeOffset.Now) { Action = action });
            Report();
        }

        public void Report() => StatusChanged?.Invoke(this, EventArgs.Empty);

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Stopped++;
            return Task.CompletedTask;
        }
    }
}

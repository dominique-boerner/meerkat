using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Programs;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Ssh;

namespace Meerkat.Widgets.Server.ViewModels;

public sealed partial class ServerWidgetViewModel(
    IServerProbe probe,
    ServerSettingsSource settingsSource,
    IOverlayState overlayState,
    IOverlayCommands overlayCommands,
    TimeProvider timeProvider,
    IProgramLauncher? programLauncher = null,
    IWidgetMachineActions? machineActions = null) : ObservableObject
{
    public const string TerminalActionId = "open-terminal";
    public const string CheckActionId = "check-servers";


    private const string StatusLabel = "Server";

    private static readonly TimeSpan ClockInterval = TimeSpan.FromSeconds(5);

    // How long a notice about something that went well stays.
    private static readonly TimeSpan NoticeLifetime = TimeSpan.FromMinutes(1);

    private readonly IProgramLauncher _programLauncher = programLauncher ?? new ProgramLauncher();

    // Kept here and not with the hosts, which are made anew whenever the settings change.
    private readonly List<HostNotice> _notices = [];

    private CancellationTokenSource? _cancellation;
    private CancellationTokenSource? _hostsCancellation;
    private Task _clockLoop = Task.CompletedTask;
    private Task _hostLoops = Task.CompletedTask;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private string? _actionError;

    /// <summary>Raised when <see cref="Status"/> or <see cref="Alerts"/> changed.</summary>
    public event EventHandler? StatusChanged;

    public ObservableCollection<HostViewModel> Hosts { get; } = [];

    /// <summary>The widget's entry in the status bar; null while no host is configured.</summary>
    public WidgetStatus? Status { get; private set; }

    public IReadOnlyList<WidgetAlert> Alerts { get; private set; } = [];

    public void Start()
    {
        if (_cancellation is not null)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        settingsSource.Changed += OnSettingsChanged;
        if (machineActions is not null)
        {
            machineActions.Changed += OnMachineActionsChanged;
        }

        LoadHosts();
        _clockLoop = RunClockLoopAsync(_cancellation.Token);
    }

    public async Task StopAsync()
    {
        if (_cancellation is null)
        {
            return;
        }

        settingsSource.Changed -= OnSettingsChanged;
        if (machineActions is not null)
        {
            machineActions.Changed -= OnMachineActionsChanged;
        }

        await _cancellation.CancelAsync();
        await StopHostLoopsAsync();
        await _clockLoop;
        _cancellation.Dispose();
        _cancellation = null;
    }

    /// <summary>Checks one host now. Also used by the polling loops.</summary>
    public async Task CheckAsync(HostViewModel host, CancellationToken cancellationToken)
    {
        if (host.IsPaused)
        {
            return;
        }

        try
        {
            // Polling never accepts a host key on its own; that takes an explicit decision by the user.
            var snapshot = await probe.ProbeAsync(host.Host, HostKeyPolicy.Strict, cancellationToken);
            host.ApplySnapshot(snapshot, timeProvider.GetLocalNow());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            host.ApplyFailure(exception, timeProvider.GetLocalNow());
        }

        UpdateStatus();
    }

    /// <summary>What the widget offers in the action search, for the servers watched right now.</summary>
    public IReadOnlyList<WidgetAction> Actions => Hosts.Count == 0 ? [] :
    [
        .. MachineSearchActions(),
        .. Hosts.SelectMany(ProgramActions),
        new()
        {
            Id = TerminalActionId,
            Title = "Open SSH terminal",
            TargetPrompt = "Choose a server …",
            Targets = () =>
            [
                new WidgetActionTargetGroup("Servers",
                [
                    .. Hosts.Select(host => new WidgetActionTarget(
                        host.Host.Id,
                        host.Name,
                        host.Address,
                        host.IsOnline ? WidgetSeverity.Ok : host.IsIdle ? null : WidgetSeverity.Error)),
                ]),
            ],
            Run = (target, _) =>
            {
                if (Hosts.FirstOrDefault(host => host.Host.Id == target?.Id) is not { } host)
                {
                    return Task.FromResult(WidgetActionResult.Failure($"{target?.Title ?? "The server"} is no longer watched"));
                }

                try
                {
                    probe.OpenTerminal(host.Host);
                    return Task.FromResult(WidgetActionResult.Done);
                }
                catch (Exception exception)
                {
                    return Task.FromResult(WidgetActionResult.Failure("The terminal could not be opened", exception.Message));
                }
            },
        },
        new()
        {
            Id = CheckActionId,
            Title = "Check all servers now",
            Run = async (_, _) =>
            {
                var hosts = Hosts.Where(host => !host.IsPaused).ToList();
                await Task.WhenAll(hosts.Select(RecheckAsync));
                var failed = hosts.Where(host => !host.IsOnline && !host.IsOff).ToList();
                if (failed.Count > 0)
                {
                    return WidgetActionResult.Failure(failed.Count == 1 ? "1 server has a problem" : $"{failed.Count} servers have a problem", string.Join(", ", failed.Select(host => host.Name)));
                }

                var off = hosts.Count(host => host.IsOff);
                var on = hosts.Count - off;
                var fine = on == 1 ? "The server is fine" : $"All {on} servers are fine";
                return WidgetActionResult.Success(off == 0 ? fine
                    : on == 0 ? (off == 1 ? "The server is off" : $"All {off} servers are off")
                    : $"{(on == 1 ? "1 server is fine" : $"{on} servers are fine")}, {off} off");
            },
        },
    ];

    /// <summary>Removes notices that have been read by now; failures stay until the user dismisses them.</summary>
    public void ExpireNotices(DateTimeOffset now)
    {
        if (_notices.RemoveAll(notice => !notice.IsFailure && !notice.IsRunning && now - notice.At >= NoticeLifetime) > 0)
        {
            ShowNotices();
        }
    }

    private IReadOnlyList<HostMenuEntry> BuildMenu(HostViewModel host) =>
    [
        .. MachineMenuEntries(host),
        .. host.Host.MenuEntries.Select(entry => new HostMenuEntry(
            entry.AskFirst ? $"{entry.DisplayName} …" : entry.DisplayName,
            new RelayCommand(() => ChooseEntry(host, entry)))),
    ];

    /// <summary>The user's own menu entries of a machine, as actions of the action search.</summary>
    private IEnumerable<WidgetAction> ProgramActions(HostViewModel host) => host.Host.MenuEntries.Select((entry, index) =>
    {
        // Entries may share a title; their ids must not.
        var isFirst = host.Host.MenuEntries.Take(index).All(earlier => earlier.DisplayName != entry.DisplayName);
        return new WidgetAction
        {
            Id = $"run:{host.Host.Id}:{entry.DisplayName}{(isFirst ? string.Empty : $":{index}")}",
            Title = $"{entry.DisplayName} ({host.Name})",
            Confirm = entry.AskFirst
                ? _ => new WidgetActionConfirmation($"Run “{entry.DisplayName}” for {host.Name}?", entry.CommandText, "Run")
                : null,
            Run = (_, _) => Task.FromResult(RunEntry(host.Host, entry)),
        };
    });

    private void ChooseEntry(HostViewModel host, ServerMenuEntry entry)
    {
        if (entry.AskFirst)
        {
            host.PendingEntry = entry;
        }
        else
        {
            RunEntry(host.Host, entry);
        }
    }

    [RelayCommand]
    private void ConfirmEntry(HostViewModel host)
    {
        if (host.PendingEntry is { } entry)
        {
            host.PendingEntry = null;
            RunEntry(host.Host, entry);
        }
    }

    [RelayCommand]
    private void CancelEntry(HostViewModel host) => host.PendingEntry = null;

    /// <summary>Starts the program of a menu entry; how it ends is shown with the machine when it does.</summary>
    private WidgetActionResult RunEntry(ServerHost host, ServerMenuEntry entry)
    {
        var title = entry.DisplayName;
        var running = new HostNotice(host.Id, $"run:{title}", $"{title} is running …", timeProvider.GetLocalNow()) { IsRunning = true };
        Task<ProgramExit> exit;
        try
        {
            exit = _programLauncher.Start(entry.Program, entry.Arguments ?? []);
        }
        catch (Exception exception)
        {
            ShowNotice(running with { Text = $"{title} could not be started.", IsRunning = false, IsFailure = true, Details = exception.Message });
            UpdateStatus();
            return WidgetActionResult.Failure($"{title} could not be started", exception.Message);
        }

        ShowNotice(running);
        UpdateStatus();
        _ = FollowProgramAsync(host, title, running, exit);
        return WidgetActionResult.Success($"{title} started");
    }

    private async Task FollowProgramAsync(ServerHost host, string title, HostNotice running, Task<ProgramExit> exit)
    {
        var over = running with { IsRunning = false, Text = $"{title} finished." };
        try
        {
            var result = await exit;
            if (result.ExitCode != 0)
            {
                over = over with
                {
                    Text = $"{title} failed with exit code {result.ExitCode}.",
                    IsFailure = true,
                    Details = result.ErrorTail,

                    // The user has most likely closed the panel long ago.
                    AlertTitle = $"{host.Name}: {title} failed",
                };
            }
        }
        catch (Exception exception)
        {
            over = over with { Text = $"{title} failed.", IsFailure = true, Details = exception.Message, AlertTitle = $"{host.Name}: {title} failed" };
        }

        _notices.Remove(running);

        // The machine may have been taken off the widget in the meantime.
        if (Hosts.Any(candidate => candidate.Host.Id == host.Id))
        {
            ShowNotice(over with { At = timeProvider.GetLocalNow() });
        }

        UpdateStatus();
    }

    private void ShowNotice(HostNotice notice)
    {
        _notices.RemoveAll(older => older.HostId == notice.HostId && older.Key == notice.Key && !older.IsRunning);
        _notices.Add(notice);
        ShowNotices();
    }

    /// <summary>Hands every machine its notices.</summary>
    private void ShowNotices()
    {
        foreach (var host in Hosts)
        {
            List<HostNotice> notices = [.. _notices.Where(notice => notice.HostId == host.Host.Id)];
            if (!notices.SequenceEqual(host.Notices))
            {
                host.Notices = notices;
            }
        }
    }

    [RelayCommand]
    private void DismissNotice(HostNotice notice)
    {
        _notices.Remove(notice);
        ShowNotices();
        UpdateStatus();
    }

    [RelayCommand]
    private async Task RecheckAsync(HostViewModel host)
    {
        host.IsBusy = true;
        try
        {
            await CheckAsync(host, _cancellation?.Token ?? CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped during the check.
        }
        finally
        {
            host.IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task TrustHostKeyAsync(HostViewModel host)
    {
        host.IsBusy = true;
        try
        {
            var snapshot = await probe.TrustHostKeyAsync(host.Host, _cancellation?.Token ?? CancellationToken.None);
            host.ApplySnapshot(snapshot, timeProvider.GetLocalNow());
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped while connecting.
        }
        catch (Exception exception)
        {
            host.ApplyFailure(exception, timeProvider.GetLocalNow());
        }
        finally
        {
            host.IsBusy = false;
        }

        UpdateStatus();
    }

    [RelayCommand]
    private void PauseHost(HostViewModel host) => SetPaused(host, isPaused: true);

    [RelayCommand]
    private void ResumeHost(HostViewModel host) => SetPaused(host, isPaused: false);

    [RelayCommand]
    private void ToggleExpanded(HostViewModel host) => host.IsExpanded = !host.IsExpanded;

    [RelayCommand]
    private void OpenTerminal(HostViewModel host)
    {
        try
        {
            probe.OpenTerminal(host.Host);
            ActionError = null;
        }
        catch (Exception exception)
        {
            ActionError = $"The terminal could not be opened: {exception.Message}";
        }
    }

    [RelayCommand]
    private void OpenSettings() => overlayCommands.OpenSettings();

    private void SetPaused(HostViewModel host, bool isPaused)
    {
        host.SetPaused(isPaused);

        // Saved without announcing new settings: reloading all hosts would throw away their CPU history.
        settingsSource.Save();
        if (!isPaused && _hostsCancellation is { } cancellation)
        {
            _hostLoops = Task.WhenAll(_hostLoops, RunHostLoopAsync(host, cancellation.Token));
        }

        UpdateStatus();
    }

    private void LoadHosts()
    {
        var hosts = settingsSource.Current.Hosts;
        Hosts.Clear();
        foreach (var host in hosts)
        {
            var viewModel = new HostViewModel(host);
            viewModel.Menu = BuildMenu(viewModel);
            Hosts.Add(viewModel);
        }

        _notices.RemoveAll(notice => hosts.All(host => host.Id != notice.HostId));
        ShowNotices();

        IsEmpty = Hosts.Count == 0;
        Summary = Hosts.Count == 1 ? "1 host" : $"{Hosts.Count} hosts";
        UpdateStatus();

        _hostsCancellation = CancellationTokenSource.CreateLinkedTokenSource(_cancellation?.Token ?? CancellationToken.None);
        var cancellationToken = _hostsCancellation.Token;
        _hostLoops = Task.WhenAll(Hosts.Where(host => !host.IsPaused).Select(host => RunHostLoopAsync(host, cancellationToken)));
    }

    private async Task StopHostLoopsAsync()
    {
        if (_hostsCancellation is null)
        {
            return;
        }

        await _hostsCancellation.CancelAsync();
        await _hostLoops;
        _hostsCancellation.Dispose();
        _hostsCancellation = null;
    }

    private async void OnSettingsChanged(object? sender, EventArgs e)
    {
        // Hosts may have been added, removed or changed; starting over is simpler and safer than patching loops.
        await StopHostLoopsAsync();
        if (_cancellation is { IsCancellationRequested: false })
        {
            LoadHosts();
        }
    }

    private async Task RunHostLoopAsync(HostViewModel host, CancellationToken cancellationToken)
    {
        var generation = host.MonitoringGeneration;
        try
        {
            while (host.MonitoringGeneration == generation)
            {
                await WaitUntilVisibleAsync(cancellationToken);
                await CheckAsync(host, cancellationToken);
                await Task.Delay(settingsSource.Current.GetInterval(host.Host), timeProvider, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped or the hosts were reloaded.
        }
    }

    /// <summary>Keeps "checked 12 s ago" style texts moving between checks.</summary>
    private async Task RunClockLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(ClockInterval, timeProvider, cancellationToken);
                if (overlayState.IsPanelOpen)
                {
                    var now = timeProvider.GetLocalNow();
                    ExpireNotices(now);
                    foreach (var host in Hosts)
                    {
                        host.UpdateTimes(now);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Widget was stopped.
        }
    }

    private async Task WaitUntilVisibleAsync(CancellationToken cancellationToken)
    {
        while (!overlayState.IsVisible)
        {
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnChanged(object? sender, EventArgs e) => changed.TrySetResult();

            overlayState.Changed += OnChanged;
            try
            {
                // Re-check after subscribing so a change between the loop condition and the subscription is not missed.
                if (!overlayState.IsVisible)
                {
                    await changed.Task.WaitAsync(cancellationToken);
                }
            }
            finally
            {
                overlayState.Changed -= OnChanged;
            }
        }
    }

    /// <summary>Derives what the shell shows about this widget and keeps hosts with problems at the top.</summary>
    private void UpdateStatus()
    {
        // A machine that came or went offline may be offered something else.
        ShowMachineActions();

        var monitored = Hosts.Where(host => !host.IsPaused).ToList();

        // A program that failed is worth a card, but nothing is broken that would turn the status red.
        var failedPrograms = _notices
            .Where(notice => notice.AlertTitle is not null)
            .Select(notice => new WidgetAlert(
                WidgetSeverity.Warning,
                notice.AlertTitle!,
                notice.HasDetails ? notice.Details!.Split('\n')[^1] : notice.Text,
                notice.At)
            {
                Prominent = true,
            });
        if (monitored.Count == 0)
        {
            Status = null;
            Alerts = [.. failedPrograms];
        }
        else
        {
            Alerts = [.. monitored.SelectMany(host => host.Alerts), .. failedPrograms];
            // The figure counts every watched machine; one that is off as expected only leaves the color alone.
            Status = new WidgetStatus(
                StatusLabel,
                $"{monitored.Count(host => host.IsOnline)}/{monitored.Count}",
                Alerts.Count == 0 ? WidgetSeverity.Ok : Alerts.Max(alert => alert.Severity));
        }

        var ordered = Hosts
            .OrderByDescending(host => host.IsPaused ? WidgetSeverity.Ok : host.Severity)
            .ThenBy(host => host.IsPaused)
            .ThenBy(host => host.IsOff)
            .ThenBy(host => host.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        for (var index = 0; index < ordered.Count; index++)
        {
            var currentIndex = Hosts.IndexOf(ordered[index]);
            if (currentIndex != index)
            {
                Hosts.Move(currentIndex, index);
            }
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}

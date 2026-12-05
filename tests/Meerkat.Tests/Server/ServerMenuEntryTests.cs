using System.IO;
using System.Text.Json;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Server.Programs;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Server.ViewModels;

namespace Meerkat.Tests.Server;

public class ServerMenuEntryTests
{
    private readonly FakeProgramLauncher _launcher = new();

    private static readonly ServerMenuEntry Sync = new() { Title = "Sync", Program = "~/.local/bin/sync-files", Arguments = ["--dry-run"] };

    private static readonly ServerMenuEntry Reboot = new() { Title = "Reboot", Program = "reboot-it", AskFirst = true };

    [Fact]
    public async Task Entry_RunsItsProgramAndSaysHowItGoes()
    {
        var viewModel = Start();
        var host = viewModel.Hosts[0];
        Assert.Equal(["Sync", "Reboot …"], host.Menu.Select(entry => entry.Title));

        host.Menu[0].Command.Execute(null);

        Assert.Equal("~/.local/bin/sync-files --dry-run", Assert.Single(_launcher.Started));
        var running = Assert.Single(host.Notices);
        Assert.Equal("Sync is running …", running.Text);
        Assert.False(running.CanDismiss);
        viewModel.ExpireNotices(DateTimeOffset.Now.AddHours(1));
        Assert.Single(host.Notices);

        await EndProgramAsync(viewModel, 0, "a warning");

        Assert.Equal("Sync finished.", Assert.Single(host.Notices).Text);
        Assert.Empty(viewModel.Alerts);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task FailedProgram_ShowsItsErrorsAndACardThatIsNotRed()
    {
        var viewModel = Start();
        var host = viewModel.Hosts[0];
        host.Menu[0].Command.Execute(null);

        await EndProgramAsync(viewModel, 2, "copying …\nThe server did not answer");

        var notice = Assert.Single(host.Notices);
        Assert.Equal("Sync failed with exit code 2.", notice.Text);
        Assert.Equal("copying …\nThe server did not answer", notice.Details);
        var alert = Assert.Single(viewModel.Alerts);
        Assert.Equal((WidgetSeverity.Warning, "nas: Sync failed", "The server did not answer", true), (alert.Severity, alert.Title, alert.Detail, alert.Prominent));

        viewModel.DismissNoticeCommand.Execute(notice);

        Assert.Empty(viewModel.Alerts);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ProgramThatCannotBeStarted_IsReported()
    {
        _launcher.Failure = new FileNotFoundException("'sync-files' was not found.");
        var viewModel = Start();
        var action = viewModel.Actions.Single(candidate => candidate.Title == "Sync (nas)");

        var result = await action.Run(null, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("Sync could not be started", result.Message);
        Assert.Equal("'sync-files' was not found.", result.Detail);
        Assert.True(Assert.Single(viewModel.Hosts[0].Notices).IsFailure);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task EntryThatAsksFirst_RunsOnlyOnceConfirmed()
    {
        var viewModel = Start();
        var host = viewModel.Hosts[0];

        host.Menu[1].Command.Execute(null);
        Assert.True(host.IsAsking);
        Assert.Equal("Run “Reboot” for nas?", host.Question);
        viewModel.CancelEntryCommand.Execute(host);
        Assert.False(host.IsAsking);
        Assert.Empty(_launcher.Started);

        host.Menu[1].Command.Execute(null);
        viewModel.ConfirmEntryCommand.Execute(host);

        Assert.False(host.IsAsking);
        Assert.Equal("reboot-it ", Assert.Single(_launcher.Started));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ActionSearch_OffersEveryEntryAndAsksWhereTheEntrySaysSo()
    {
        var viewModel = Start();
        var sync = viewModel.Actions.Single(action => action.Title == "Sync (nas)");
        var reboot = viewModel.Actions.Single(action => action.Title == "Reboot (nas)");

        Assert.Null(sync.Targets);
        Assert.Null(sync.Confirm);
        Assert.Equal("Run “Reboot” for nas?", reboot.Confirm!(null)!.Question);
        var result = await sync.Run(null, CancellationToken.None);

        // The search does not wait for a program that may run for many minutes.
        Assert.Equal("Sync started", result.Message);
        Assert.Equal(viewModel.Actions.Count, viewModel.Actions.Select(action => action.Id).Distinct().Count());
        await viewModel.StopAsync();
    }

    [Fact]
    public void SettingsFile_IsReadAndKeptByTheForm()
    {
        var use = JsonSerializer.Deserialize<ServerMachineUse>(
            """{"MachineId":"nas","MenuEntries":[{"Title":"Sync","Program":"~/.local/bin/sync-files","Arguments":["--dry-run"],"AskFirst":true},{"Program":"/usr/bin/true","Arguments":null},{"Title":"nothing"}]}""")!;
        var page = new ServerSettingsPageViewModel(new ServerWidgetSettings { Machines = [use] }, [new SshMachine { Id = "nas", Address = "nas" }]);

        page.Machines[0].IsPaused = true;
        var stored = page.ToSettings().Machines[0];

        Assert.Equal(3, stored.MenuEntries.Count);
        Assert.Equal(["--dry-run"], stored.MenuEntries[0].Arguments);
        Assert.True(stored.MenuEntries[0].AskFirst);

        // Entries without a program are not offered; one without a title goes by the name of its program.
        var host = ServerHost.From(new SshMachine { Id = "nas", Address = "nas" }, stored);
        Assert.Equal(["Sync", "true"], host.MenuEntries.Select(entry => entry.DisplayName));
        Assert.Empty(JsonSerializer.Deserialize<ServerMachineUse>("""{"MachineId":"nas"}""")!.MenuEntries);
    }

    // The widget hears of the end of a program a moment later.
    private async Task EndProgramAsync(ServerWidgetViewModel viewModel, int exitCode, string errorTail)
    {
        var told = new TaskCompletionSource();
        viewModel.StatusChanged += (_, _) => told.TrySetResult();
        _launcher.End(exitCode, errorTail);
        await told.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private ServerWidgetViewModel Start()
    {
        var source = new ServerSettingsSource(new InMemoryWidgetSettingsStore());
        source.Current.Hosts.Add(new ServerHost { Id = "nas", Name = "nas", Address = "nas", MenuEntries = [Sync, Reboot] });

        // Hidden, so that nothing is checked.
        var viewModel = new ServerWidgetViewModel(
            new FakeServerProbe(), source, new FakeOverlayState(), new FakeOverlayCommands(), TimeProvider.System, programLauncher: _launcher);
        viewModel.Start();
        return viewModel;
    }

    private sealed class FakeProgramLauncher : IProgramLauncher
    {
        private TaskCompletionSource<ProgramExit> _exit = new();

        public List<string> Started { get; } = [];

        public Exception? Failure { get; set; }

        public Task<ProgramExit> Start(string program, IReadOnlyList<string> arguments)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Started.Add($"{program} {string.Join(' ', arguments)}");
            _exit = new TaskCompletionSource<ProgramExit>();
            return _exit.Task;
        }

        public void End(int exitCode, string errorTail) => _exit.SetResult(new ProgramExit(exitCode, errorTail));
    }
}

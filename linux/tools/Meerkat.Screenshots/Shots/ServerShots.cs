using System.Net;
using System.Net.NetworkInformation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Programs;
using Meerkat.Widgets.Server.Settings;
using Meerkat.Widgets.Server.ViewModels;
using Meerkat.Widgets.Server.Views;

namespace Meerkat.Screenshots.Shots;

/// <summary>The Server widget: its page with the heading above it, and its settings, on made-up machines.</summary>
internal sealed class ServerShots : IShots
{
    // The content of the panel at its default and its smallest width, and of the settings window.
    private const double PanelWidth = 592;
    private const double NarrowPanelWidth = 432;
    private const double SettingsWidth = 640;

    public IEnumerable<Shot> Shots() =>
    [
        Widget("server-widget", PanelWidth, demo => demo.Everyday()),
        Widget("server-widget-narrow", NarrowPanelWidth, demo => demo.Everyday()),
        Widget("server-widget-states", PanelWidth, demo => demo.AllStates()),
        Widget("server-widget-off", PanelWidth, demo => demo.SwitchedOff()),
        Widget("server-widget-buttons", NarrowPanelWidth, demo => demo.SwitchedOff()),
        Menu("server-widget-menu"),
        MachineAction("server-widget-action-menu", openChooser: false, choose: false),
        MachineAction("server-widget-action-choose", openChooser: true, choose: false),
        MachineAction("server-widget-action-confirm", openChooser: true, choose: true),
        Widget("server-widget-programs", PanelWidth, demo => demo.Programs()),
        Widget("server-widget-empty", PanelWidth, demo =>
        {
            demo.ViewModel.Start();
            return Task.CompletedTask;
        }),
        Settings("server-settings", () => ServerDemo.SettingsPage(), async model =>
        {
            model.Machines[0].IsOpen = true;
            await model.Machines[0].CheckCommand.ExecuteAsync(null);
        }),
        Settings("server-settings-errors", () => ServerDemo.SettingsPage(), async model =>
        {
            var first = model.Machines[0];
            first.IsOpen = true;
            first.DiskWarningPercent = 97;
            var second = model.Machines[1];
            second.IsOpen = true;
            second.IsPaused = true;
            await second.CheckCommand.ExecuteAsync(null);
        }),
        Settings("server-settings-not-a-number", () => ServerDemo.SettingsPage(), model =>
        {
            model.Machines[0].IsOpen = true;
            return Task.CompletedTask;
        }, window =>
        {
            var boxes = window.GetVisualDescendants().OfType<TextBox>().ToList();
            // As if typed and then left: only then is the text handed over.
            boxes[1].Focus();
            boxes[1].Text = "lots";
            boxes[2].Focus();
        }),
        Settings("server-settings-picker", () => ServerDemo.SettingsPage(), _ => Task.CompletedTask, window =>
        {
            AddButton(window).IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            var choice = window.GetVisualDescendants().OfType<Button>().First(button => button.DataContext is SshMachine);
            Hover(window, choice);
        }),
        Settings("server-settings-no-machines", () => ServerDemo.SettingsPage(machines: 0), _ => Task.CompletedTask, window =>
        {
            var button = AddButton(window);
            Hover(window, button);
            ToolTip.SetIsOpen((Control)button.Parent!, true);
        }),
        Settings("server-settings-none-chosen", () => ServerDemo.SettingsPage(chosen: 0), _ => Task.CompletedTask),
    ];

    // A radio button is a toggle button as well, so the content tells which one is meant.
    private static ToggleButton AddButton(Window window) =>
        window.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Content as string == "+ Machine");

    private static void Hover(Window window, Control control)
    {
        Dispatcher.UIThread.RunJobs();
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        if (middle is { } point)
        {
            window.MouseMove(point, RawInputModifiers.None);
        }
    }

    private static Shot Widget(string name, double width, Func<ServerDemo, Task> arrange) =>
        Widget(new Lazy<ServerDemo>(() => new ServerDemo()), name, width, arrange);

    private static Shot Widget(Lazy<ServerDemo> demo, string name, double width, Func<ServerDemo, Task> arrange)
    {
        return new Shot(name, () => new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            Children =
            {
                new ServerHeaderView { DataContext = demo.Value.ViewModel },
                new ServerWidgetView { DataContext = demo.Value.ViewModel },
            },
        })
        {
            Width = width,
            Prepare = _ => arrange(demo.Value),
        };
    }

    // The context menu of a machine that is off, after it was used once.
    private static Shot Menu(string name)
    {
        var demo = new Lazy<ServerDemo>(() => new ServerDemo());
        var widget = Widget(demo, name, PanelWidth, scene => scene.SwitchedOff());
        return widget with
        {
            Height = 460,
            Prepare = async window =>
            {
                await demo.Value.SwitchedOff();
                var host = demo.Value.ViewModel.Hosts.Single(machine => machine.Name == "render-01");
                host.Menu[0].Command.Execute(null);
                Dispatcher.UIThread.RunJobs();
                var card = window.GetVisualDescendants().OfType<Border>()
                    .Single(border => border.Classes.Contains("host") && border.DataContext == host);
                var point = card.TranslatePoint(new Point(180, 18), window)!.Value;
                window.MouseMove(point, RawInputModifiers.None);
                window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
                window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
            },
        };
    }

    // What another widget offers for a machine: in its menu, then chosen and asked about on its card.
    private static Shot MachineAction(string name, bool openChooser, bool choose)
    {
        var demo = new Lazy<ServerDemo>(() => new ServerDemo { MachineActions = new DemoMachineActions() });
        var widget = Widget(demo, name, PanelWidth, scene => scene.Everyday());
        return widget with
        {
            Height = 620,
            Prepare = async window =>
            {
                await demo.Value.Everyday();
                var host = demo.Value.ViewModel.Hosts.Single(machine => machine.Name == "build-01");
                if (openChooser)
                {
                    host.Menu.Single(entry => entry.Title == "Switch release …").Command.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    if (choose)
                    {
                        demo.Value.ViewModel.ChooseMachineChoiceCommand.Execute(host.Prompt!.Choices[0]);
                    }

                    return;
                }

                Dispatcher.UIThread.RunJobs();
                var card = window.GetVisualDescendants().OfType<Border>()
                    .Single(border => border.Classes.Contains("host") && border.DataContext == host);
                var point = card.TranslatePoint(new Point(180, 18), window)!.Value;
                window.MouseMove(point, RawInputModifiers.None);
                window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
                window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
            },
        };
    }

    private static Shot Settings(
        string name,
        Func<ServerSettingsPageViewModel> create,
        Func<ServerSettingsPageViewModel, Task> arrange,
        Action<Window>? interact = null)
    {
        var model = new Lazy<ServerSettingsPageViewModel>(create);
        return new Shot(name, () => new ServerSettingsView { DataContext = model.Value })
        {
            Width = SettingsWidth,
            Height = interact is null ? null : 330,
            Prepare = async window =>
            {
                await arrange(model.Value);
                Dispatcher.UIThread.RunJobs();
                interact?.Invoke(window);
            },
        };
    }

    private sealed class ServerDemo
    {
        private readonly DemoProbe _probe = new();
        private readonly DemoLauncher _launcher = new();
        private readonly DemoClock _clock = new();
        private readonly DemoStore _store = new();
        private readonly MachineRegistry _machines;
        private ServerWidgetViewModel? _viewModel;

        public ServerDemo() => _machines = new MachineRegistry(_store, new DemoSecrets());

        public IWidgetMachineActions? MachineActions { get; init; }

        // Built on first use, so that the machines of a scene are entered before the widget loads them.
        public ServerWidgetViewModel ViewModel => _viewModel ??= new ServerWidgetViewModel(
            _probe, new ServerSettingsSource(_store, _machines), new DemoOverlay(), new DemoOverlay(), _clock, _launcher, MachineActions);

        public static ServerSettingsPageViewModel SettingsPage(int machines = 3, int chosen = 2)
        {
            SshMachine[] all =
            [
                new() { Id = "build", Name = "build-01", Address = "build-01.example.internal", User = "deploy" },
                new() { Id = "db", Name = "db-01", Address = "10.0.4.12", User = "postgres", Port = 2222 },
                new() { Id = "edge", Name = "edge-gateway", Address = "edge.example.com", User = "ops" },
            ];
            ServerMachineUse[] uses =
            [
                new() { MachineId = "build", Services = ["docker", "nginx", "node-exporter"], MayBeOff = true },
                new() { MachineId = "db", Services = ["postgresql"], DiskWarningPercent = 75, DiskErrorPercent = 90 },
            ];
            var probe = new DemoProbe();
            probe.Next["build-01.example.internal"] = DemoProbe.Snapshot(services: [new("docker", "active"), new("node-exporter", "inactive")]);
            probe.Next["10.0.4.12"] = new ProbeException(ProbeFailureKind.AuthenticationFailed, "Permission denied (publickey).");
            return new ServerSettingsPageViewModel(
                new ServerWidgetSettings { Machines = [.. uses.Take(chosen)] },
                [.. all.Take(machines)],
                probe,
                () => { });
        }

        /// <summary>Servers that are fine, one that needs a look and one that does not answer.</summary>
        public async Task Everyday()
        {
            Watch(
                Use("build-01", "build-01.example.internal", "docker", "nginx", "node-exporter"),
                Use("db-01", "10.0.4.12", "postgresql"),
                Use("web-01", "web-01.example.com", "nginx"),
                Use("edge-gateway", "edge.example.com"));
            ViewModel.Start();

            await HistoryAsync(Host("build-01"), 91, new("docker", "active"), new("nginx", "active"), new("node-exporter", "inactive"));
            await CheckAsync(Host("db-01"), DemoProbe.Snapshot(diskUsedPercent: 64, load: 0.42));
            await CheckAsync(Host("web-01"), DemoProbe.Snapshot(diskUsedPercent: 38, load: 0.08, uptime: TimeSpan.FromHours(7)));
            var edge = Host("edge-gateway");
            await CheckAsync(edge, DemoProbe.Snapshot());
            _clock.Advance(TimeSpan.FromMinutes(1));
            await CheckAsync(edge, new ProbeException(ProbeFailureKind.Unreachable, "Connection timed out"));
            _clock.Advance(TimeSpan.FromMinutes(12));
            await CheckAsync(edge, new ProbeException(ProbeFailureKind.Unreachable, "Connection timed out"));
        }

        public async Task AllStates()
        {
            Watch(
                Use("full-disk", "files.example.internal", "smbd"),
                Use("healthy", "healthy.example.internal"),
                Use("locked-out", "10.0.4.20"),
                Use("reinstalled", "10.0.4.21"),
                Use("newcomer", "10.0.4.22"),
                Use("waiting", "10.0.4.23"),
                Use("holiday", "10.0.4.24") with { IsPaused = true });
            ViewModel.Start();

            await HistoryAsync(Host("full-disk"), 97, new ServiceState("smbd", "failed"));
            await HistoryAsync(Host("healthy"), 52);
            Host("healthy").IsExpanded = true;
            await CheckAsync(Host("locked-out"), new ProbeException(ProbeFailureKind.AuthenticationFailed, "Permission denied (publickey,password)."));
            await CheckAsync(Host("reinstalled"), new ProbeException(ProbeFailureKind.HostKeyChanged, "Host key changed", "ED25519 SHA256:q1Zr7mW0c2Xl9oYk3bTfHn8sVd4eJpA5uCiGgLwMxRk"));
            await CheckAsync(Host("newcomer"), new ProbeException(ProbeFailureKind.HostKeyUnknown, "Host key unknown"));
            _probe.TerminalFailure = new InvalidOperationException("No terminal program was found.");
            ViewModel.OpenTerminalCommand.Execute(Host("healthy"));
        }

        /// <summary>Machines that are off as expected, next to one that should answer and does not.</summary>
        public async Task SwitchedOff()
        {
            var render = Use("render-01", "render-01.example.internal");
            var backup = Use("backup-01", "backup-01.example.internal");
            render.Use.MayBeOff = true;
            render.Use.MenuEntries =
            [
                new() { Title = "Sync", Program = "~/.local/bin/sync-files" },
                new() { Title = "Sync (dry run)", Program = "~/.local/bin/sync-files", Arguments = ["--dry-run"] },
                new() { Title = "Shut down", Program = "~/.local/bin/shut-down", AskFirst = true },
            ];
            backup.Use.MayBeOff = true;
            Watch(
                Use("build-01", "build-01.example.internal", "docker"),
                render,
                backup,
                Use("edge-gateway", "edge.example.com"),
                Use("holiday", "10.0.4.24") with { IsPaused = true });
            ViewModel.Start();

            await CheckAsync(Host("build-01"), DemoProbe.Snapshot(services: [new("docker", "active")]));
            await CheckAsync(Host("render-01"), DemoProbe.Snapshot());
            _clock.Advance(TimeSpan.FromMinutes(25));
            var noAnswer = new ProbeException(ProbeFailureKind.Unreachable, "SSH timeout") { IsNoAnswer = true };
            await CheckAsync(Host("render-01"), noAnswer);
            await CheckAsync(Host("backup-01"), noAnswer);
            await CheckAsync(Host("edge-gateway"), noAnswer);
        }

        /// <summary>Own menu entries: one that failed, one still running and one that asks first.</summary>
        public async Task Programs()
        {
            await SwitchedOff();
            var render = Host("render-01");
            render.Menu[0].Command.Execute(null);
            _launcher.Fail(2, "Copying to render-01 …\nssh: connect to host render-01 port 22: Connection timed out\nsync: nothing was copied");
            render.Menu[1].Command.Execute(null);
            render.Menu[2].Command.Execute(null);
        }

        private static Watched Use(string name, string address, params string[] services) => new(
            new SshMachine { Id = name, Name = name, Address = address, User = "ops" },
            new ServerMachineUse { MachineId = name, Services = [.. services] });

        private void Watch(params Watched[] watched)
        {
            foreach (var entry in watched)
            {
                _machines.Save(entry.Machine);
                entry.Use.IsPaused = entry.IsPaused;
            }

            _store.Save("server", new ServerWidgetSettings { Machines = [.. watched.Select(entry => entry.Use)] });
        }

        private HostViewModel Host(string name) => ViewModel.Hosts.Single(host => host.Name == name);

        private Task CheckAsync(HostViewModel host, object response)
        {
            _probe.Next[host.Address] = response;
            return ViewModel.CheckAsync(host, CancellationToken.None);
        }

        // Half an hour of checks, so that the line of the processor load has something to draw.
        private async Task HistoryAsync(HostViewModel host, double diskUsedPercent, params ServiceState[] services)
        {
            long total = 0;
            long idle = 0;
            for (var step = 0; step <= 60; step++)
            {
                var usage = Math.Clamp(34 + (22 * Math.Sin(step / 6.0)) + (12 * Math.Sin(step / 1.7)) + (step is > 40 and < 46 ? 35 : 0), 2, 99);
                total += 1000;
                idle += (long)(1000 - (usage * 10));
                await CheckAsync(host, DemoProbe.Snapshot(diskUsedPercent: diskUsedPercent, cpu: new CpuTimes(total, idle), services: services));
                _clock.Advance(TimeSpan.FromSeconds(29));
            }
        }

        private sealed record Watched(SshMachine Machine, ServerMachineUse Use, bool IsPaused = false);
    }

    private sealed class DemoProbe : IServerProbe
    {
        /// <summary>What the next check of an address finds: a snapshot, or an exception.</summary>
        public Dictionary<string, object> Next { get; } = [];

        public Exception? TerminalFailure { get; set; }

        public static HostSnapshot Snapshot(
            double diskUsedPercent = 42,
            double load = 2.14,
            CpuTimes? cpu = null,
            TimeSpan? uptime = null,
            IReadOnlyList<ServiceState>? services = null) => new(
            "Ubuntu 24.04.5 LTS",
            uptime ?? TimeSpan.FromDays(41.5),
            load,
            load * 0.87,
            load * 0.66,
            8,
            cpu ?? new CpuTimes(1000, 900),
            32L << 30,
            (32L << 30) - (long)(18.6 * (1L << 30)),
            500_000_000_000,
            (long)(500_000_000_000 * diskUsedPercent / 100),
            services ?? [],
            TimeSpan.FromMilliseconds(23));

        public Task<HostSnapshot> ProbeAsync(ServerHost host, HostKeyPolicy policy, CancellationToken cancellationToken, string? password = null)
        {
            var response = Next.GetValueOrDefault(host.Address) ?? Snapshot();
            return response is Exception exception ? Task.FromException<HostSnapshot>(exception) : Task.FromResult((HostSnapshot)response);
        }

        public Task<HostSnapshot> TrustHostKeyAsync(ServerHost host, CancellationToken cancellationToken) => Task.FromResult(Snapshot());

        public void OpenTerminal(ServerHost host)
        {
            if (TerminalFailure is not null)
            {
                throw TerminalFailure;
            }
        }
    }

    // Something a plugin might offer for every machine that answers.
    private sealed class DemoMachineActions : IWidgetMachineActions
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<WidgetMachineActionOffer> For(WidgetMachine machine) => !machine.IsOnline ? [] :
        [
            new("releases", new WidgetMachineAction
            {
                Id = "switch",
                Title = "Switch release …",
                Chooser = new WidgetMachineChooser
                {
                    LoadingText = "Reading the releases …",
                    ChooseText = "Switch to",
                    Load = _ => Task.FromResult(new WidgetMachineChoices(
                        "Running 2.4.0. Switch to:",
                        [new("1", "2.3.2, the last stable one", "2.3.2"), new("2", "2.5.0 release candidate", "2.5.0")])),
                },
                Confirm = choice => new WidgetActionConfirmation($"Switch {machine.Name} to {choice!.Title}?", "The service restarts and is away for a moment.", "Switch"),
                Run = (_, _) => Task.FromResult(WidgetActionResult.Success("Switched.")),
            }),
        ];
    }

    // Starts nothing: a program runs until the scene ends it.
    private sealed class DemoLauncher : IProgramLauncher
    {
        private TaskCompletionSource<ProgramExit> _exit = new();

        public Task<ProgramExit> Start(string program, IReadOnlyList<string> arguments)
        {
            _exit = new TaskCompletionSource<ProgramExit>();
            return _exit.Task;
        }

        public void Fail(int exitCode, string errors) => _exit.SetResult(new ProgramExit(exitCode, errors));
    }

    // Hidden, so that the widget never checks on its own: every state is put there by the scene.
    private sealed class DemoOverlay : IOverlayState, IOverlayCommands
    {
        public bool IsVisible => false;

        public bool IsPanelOpen => false;

        public string PanelHotkeyText => "Ctrl+Alt+M";

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public void OpenSettings()
        {
        }

        public void OpenUrl(Uri url)
        {
        }
    }

    private sealed class DemoClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 27, 14, 3, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan time) => _now += time;
    }

    private sealed class DemoStore : IWidgetSettingsStore
    {
        private readonly Dictionary<string, object> _settings = [];

        public T Load<T>(string widgetId)
            where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

        public void Save<T>(string widgetId, T settings)
            where T : class => _settings[widgetId] = settings;
    }

    private sealed class DemoSecrets : IWidgetSecretStore
    {
        public string? Read(string key) => null;

        public void Write(string key, string secret)
        {
        }

        public void Delete(string key)
        {
        }
    }
}

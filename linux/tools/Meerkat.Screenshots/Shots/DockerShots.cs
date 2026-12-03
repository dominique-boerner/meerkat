using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.Security;
using Meerkat.Widgets.Docker.Settings;
using Meerkat.Widgets.Docker.ViewModels;
using Meerkat.Widgets.Docker.Views;

namespace Meerkat.Screenshots.Shots;

/// <summary>The Docker widget with made-up containers, images and machines; nothing is asked of any Docker.</summary>
internal sealed class DockerShots : IShots
{
    // The page is as wide as the panel of 680 leaves it, and as wide as it gets at the panel's narrowest.
    private const double PageWidth = 584;
    private const double NarrowWidth = 424;

    private static readonly SshMachine Build = new() { Id = "build", Name = "build-server", Address = "build.example.org", User = "ci" };
    private static readonly SshMachine Nas = new() { Id = "nas", Name = "nas", Address = "192.168.1.20", User = "admin", Port = 2222 };
    private static readonly SshMachine Web = new() { Id = "web", Name = "web-01", Address = "web-01.example.org", User = "deploy" };

    public IEnumerable<Shot> Shots() =>
    [
        Header(),
        Containers("docker-containers", PageWidth),
        Containers("docker-containers-narrow", NarrowWidth),
        Containers("docker-containers-hover", PageWidth, window => HoverRow(window, "postgres")),
        Sources(),
        Failures(),
        Empty(),
        Logs("docker-logs", PageWidth, _ => { }),
        Logs("docker-logs-paused", PageWidth, panel =>
        {
            panel.IsPaused = true;
            panel.FilterText = "request";
            panel.ShowStdout = false;
        }),
        Logs("docker-logs-narrow", NarrowWidth, _ => { }),
        Security("docker-security", PageWidth),
        Security("docker-security-narrow", NarrowWidth),
        SecurityStates(),
        SecuritySwitchedOff(),
        Settings("docker-settings", settings =>
        {
            settings.Machines[0].IsOpen = true;
            settings.Machines[1].IsOpen = true;
            _ = settings.Machines[1].CheckCommand.ExecuteAsync(null);
            settings.DailyScanTime = "25:00";
            settings.IsIgnoredListOpen = true;
        }),
        SettingsPicker(),
        SettingsEmpty(),
    ];

    private static Shot Header()
    {
        var demo = new Lazy<Demo>(() => Demo.Create(Demo.Containers()));
        return new Shot("docker-header", () => new DockerHeaderView { DataContext = demo.Value.Widget }) { Width = PageWidth };
    }

    private static Shot Containers(string name, double width, Action<Window>? then = null)
    {
        var demo = new Lazy<Demo>(() => Demo.Create(Demo.Containers()));
        return Page(name, demo, width, 640, async (model, window) =>
        {
            await demo.Value.CrashAsync("payment-worker", 137);
            then?.Invoke(window);
        });
    }

    private static Shot Sources()
    {
        var demo = new Lazy<Demo>(() => Demo.Create(
            Demo.Containers()[..3],
            remotes:
            [
                (Build, false, new FakeContainers(Demo.Containers()[3..6])),
                (Web, true, new FakeContainers(Demo.Containers()[..2])),
                (Nas, false, new FakeContainers([])
                {
                    Failure = new ContainerProviderException(ContainerFailureKind.HostUnreachable, "ssh admin@192.168.1.20 docker ps", 255,
                        "ssh: connect to host 192.168.1.20 port 2222: Connection timed out"),
                }),
            ]));
        return Page("docker-sources", demo, PageWidth, 860, (model, _) =>
        {
            model.Sources[2].IsExpanded = false;
            return Task.CompletedTask;
        });
    }

    private static Shot Failures()
    {
        var demo = new Lazy<Demo>(() => Demo.Create(
            [],
            localFailure: new ContainerProviderException(ContainerFailureKind.LocalPermissionDenied, "docker ps", 1,
                "permission denied while trying to connect to the Docker daemon socket at unix:///var/run/docker.sock"),
            remotes:
            [
                (Build, false, new FakeContainers([])
                {
                    Failure = new ContainerProviderException(ContainerFailureKind.HostKeyChanged, "ssh ci@build.example.org docker ps", 255,
                        "@@@ WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED! @@@"),
                }),
            ]));
        return Page("docker-failures", demo, PageWidth, 560, (_, _) => Task.CompletedTask);
    }

    private static Shot Empty()
    {
        var demo = new Lazy<Demo>(() => Demo.Create(
            [],
            statsFailure: "docker stats failed: Error response from daemon: context deadline exceeded while waiting for the statistics of the containers to be collected"));
        return Page("docker-empty", demo, PageWidth, 220, (_, _) => Task.CompletedTask);
    }

    private static Shot Logs(string name, double width, Action<LogPanelViewModel> then)
    {
        var demo = new Lazy<Demo>(() => Demo.Create(Demo.Containers()[..5]));
        return Page(name, demo, width, 640, async (model, _) =>
        {
            var source = model.Sources[0];
            source.ShowLogsCommand.Execute(source.Containers.Single(row => row.Name == "api-gateway"));
            await Task.Delay(400);
            Dispatcher.UIThread.RunJobs();
            then(model.LogPanel!);
        });
    }

    private static Shot Security(string name, double width)
    {
        var demo = new Lazy<Demo>(() => Demo.Create(Demo.Containers()[..4]));
        return Page(name, demo, width, 520, (model, _) =>
        {
            model.ShowSecurityCommand.Execute(null);
            var security = model.Security!;
            security.SelectImageCommand.Execute(security.Sources[0].Images[0]);
            return Task.CompletedTask;
        });
    }

    private static Shot SecurityStates()
    {
        var demo = new Lazy<Demo>(() => Demo.Create(
            Demo.Containers()[..2],
            remotes:
            [
                (Build, false, new FakeContainers([])),
                (Web, false, new FakeContainers([])),
                (Nas, false, new FakeContainers([])),
                (new SshMachine { Id = "idle", Name = "staging", Address = "staging.example.org" }, false, new FakeContainers([])),
                (new SshMachine { Id = "slow", Name = "edge", Address = "edge.example.org" }, false, new FakeContainers([])),
            ],
            scanners: new Dictionary<string, ScannerKind>
            {
                ["build"] = ScannerKind.Missing,
                ["web"] = ScannerKind.Failed,
                ["nas"] = ScannerKind.Off,
                ["idle"] = ScannerKind.NoImages,
                ["slow"] = ScannerKind.Checking,
            }));
        return Page("docker-security-states", demo, PageWidth, 900, (model, _) =>
        {
            model.ShowSecurityCommand.Execute(null);
            model.Security!.Sources[0].IsExpanded = false;
            return Task.CompletedTask;
        });
    }

    private static Shot SecuritySwitchedOff()
    {
        var demo = new Lazy<Demo>(() => Demo.Create(Demo.Containers()[..2], scanLocal: false));
        return Page("docker-security-off", demo, PageWidth, 220, (model, _) =>
        {
            model.ShowSecurityCommand.Execute(null);
            return Task.CompletedTask;
        });
    }

    private static Shot Page(string name, Lazy<Demo> demo, double width, double height, Func<DockerWidgetViewModel, Window, Task> prepare) =>
        new(name, () => new DockerWidgetView { DataContext = demo.Value.Widget })
        {
            Width = width,
            Height = height,
            Prepare = async window =>
            {
                await prepare(demo.Value.Widget, window);
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(200);
            },
        };

    private static void HoverRow(Window window, string container)
    {
        Dispatcher.UIThread.RunJobs();
        var text = window.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == container);
        var middle = text.TranslatePoint(new Point(text.Bounds.Width / 2, text.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle, RawInputModifiers.None);
        ToolTip.SetIsOpen(text.GetVisualAncestors().OfType<Border>().First(border => border.Classes.Contains("row")), true);
    }

    private static Shot Settings(string name, Action<DockerSettingsPageViewModel> then, double? height = null)
    {
        var model = new Lazy<DockerSettingsPageViewModel>(() => Demo.CreateSettings([Build, Nas, Web], used: 2));
        return new Shot(name, () => new DockerSettingsView { DataContext = model.Value })
        {
            // The settings window leaves this much to the page of a widget.
            Width = 640,
            Height = height,
            Margin = 22,
            Prepare = async _ =>
            {
                then(model.Value);
                await Task.Delay(100);
            },
        };
    }

    private static Shot SettingsPicker() => Settings(
        "docker-settings-picker",
        settings => settings.IsPickerOpen = true,
        height: 520);

    private static Shot SettingsEmpty()
    {
        var model = new Lazy<DockerSettingsPageViewModel>(() => Demo.CreateSettings([], used: 0));
        return new Shot("docker-settings-empty", () => new DockerSettingsView { DataContext = model.Value })
        {
            Width = 640,
            Margin = 22,
        };
    }

    private enum ScannerKind
    {
        Ready,
        Missing,
        Failed,
        Off,
        NoImages,
        Checking,
    }

    private sealed class Demo(DockerWidgetViewModel widget, FakeContainers local)
    {
        public DockerWidgetViewModel Widget => widget;

        public static ContainerInfo[] Containers() =>
        [
            Running("api-gateway", "ghcr.io/acme/api-gateway:2.4.1", "Up 3 days"),
            Running("postgres", "postgres:16.4-alpine", "Up 3 days (healthy)"),
            Running("redis", "redis:7.4-alpine", "Up 3 days"),
            Running("payment-worker", "ghcr.io/acme/payment-worker:1.9.0", "Up 5 hours"),
            new("c-mail", "mail-relay", "ghcr.io/acme/mail-relay-with-a-rather-long-image-name:2025.11", "restarting", "Restarting (1) 12 seconds ago"),
            new("c-docs", "docs-preview", "nginx:1.27", "paused", "Up 2 hours (Paused)"),
            new("c-seed", "db-seed", "ghcr.io/acme/db-seed:latest", "exited", "Exited (0) 2 days ago"),
        ];

        public static Demo Create(
            ContainerInfo[] containers,
            Exception? localFailure = null,
            string? statsFailure = null,
            (SshMachine Machine, bool AllowActions, FakeContainers Provider)[]? remotes = null,
            Dictionary<string, ScannerKind>? scanners = null,
            bool scanLocal = true)
        {
            remotes ??= [];
            scanners ??= [];

            // Asked once and then not again for as long as a shot takes.
            var settings = new DockerWidgetSettings
            {
                CustomListIntervalSeconds = 3600,
                CustomStatsIntervalSeconds = 3600,
            };
            settings.Security.ScanLocalImages = scanLocal;
            settings.RemoteHosts =
            [
                .. remotes.Select(remote => DockerHost.From(
                    remote.Machine,
                    new DockerMachineUse
                    {
                        AllowActions = remote.AllowActions,
                        ScanImages = scanners.GetValueOrDefault(remote.Machine.Id, ScannerKind.Off) != ScannerKind.Off,
                    },
                    3600)),
            ];

            var source = new DockerSettingsSource(new Store(settings));
            var state = new State();
            var commands = new Commands();
            var store = new Scans();
            var security = new SecurityViewModel(
                source,
                (host, isScanned) =>
                {
                    var id = host?.Id ?? ContainerSourceOptions.LocalId;
                    var fake = new FakeScanner(scanners.GetValueOrDefault(id, ScannerKind.Ready));
                    var options = host is null
                        ? new SecuritySourceOptions(id, ContainerSourceOptions.ForLocal(source).Label, IsRemote: false)
                        : new SecuritySourceOptions(id, () => host.DisplayName, IsRemote: true);
                    return new SecuritySourceViewModel(fake, fake, store, source, options, state, TimeProvider.System) { IsScanned = isScanned };
                },
                commands,
                TimeProvider.System);
            var local = new FakeContainers(containers) { Failure = localFailure, StatsFailure = statsFailure };
            var widget = new DockerWidgetViewModel(
                local,
                state,
                commands,
                source,
                TimeProvider.System,
                host => remotes.Single(remote => remote.Machine.Id == host.Id).Provider,
                security);
            widget.Start();
            return new Demo(widget, local);
        }

        /// <summary>Ends a container behind Meerkat's back, which only shows with the second look at the list.</summary>
        public async Task CrashAsync(string name, int exitCode)
        {
            local.Crash(name, exitCode);
            await widget.RefreshCommand.ExecuteAsync(null);
        }

        public static DockerSettingsPageViewModel CreateSettings(SshMachine[] machines, int used)
        {
            var settings = new DockerWidgetSettings
            {
                Machines = [.. machines.Take(used).Select((machine, index) => new DockerMachineUse
                {
                    MachineId = machine.Id,
                    AllowActions = index == 0,
                    ScanImages = index == 0,
                })],
            };
            if (used > 0)
            {
                settings.Security.Ignored.Add(new IgnoredVulnerability
                {
                    Id = "CVE-2024-45490",
                    Package = "libexpat1",
                    IgnoredAt = new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero),
                });
                settings.Security.Ignored.Add(new IgnoredVulnerability
                {
                    Id = "GHSA-9wx4-h78v-vm56",
                    Package = "requests",
                    IgnoredAt = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero),
                });
            }

            return new DockerSettingsPageViewModel(
                settings,
                machines,
                new Shells(),
                _ => Task.FromException<string>(new ContainerProviderException(
                    ContainerFailureKind.HostUnreachable, "ssh admin@192.168.1.20 docker version", 255,
                    "ssh: connect to host 192.168.1.20 port 2222: No route to host")),
                () => { });
        }

        private static ContainerInfo Running(string name, string image, string status) => new($"c-{name}", name, image, "running", status);
    }

    private sealed class FakeContainers(ContainerInfo[] containers) : IContainerProvider
    {
        private readonly List<ContainerInfo> _containers = [.. containers];
        private readonly Dictionary<string, int> _exits = [];

        public Exception? Failure { get; init; }

        public string? StatsFailure { get; init; }

        public void Crash(string name, int exitCode)
        {
            var index = _containers.FindIndex(container => container.Name == name);
            _containers[index] = _containers[index] with { State = "exited", Status = $"Exited ({exitCode}) 4 seconds ago" };
            _exits[_containers[index].Id] = exitCode;
        }

        public Task<IReadOnlyList<ContainerInfo>> ListAsync(CancellationToken cancellationToken) => Failure is null
            ? Task.FromResult<IReadOnlyList<ContainerInfo>>([.. _containers])
            : Task.FromException<IReadOnlyList<ContainerInfo>>(Failure);

        public Task<IReadOnlyList<ContainerStats>> GetStatsAsync(CancellationToken cancellationToken)
        {
            if (StatsFailure is not null)
            {
                return Task.FromException<IReadOnlyList<ContainerStats>>(new InvalidOperationException(StatsFailure));
            }

            return Task.FromResult<IReadOnlyList<ContainerStats>>(
            [
                .. _containers.Where(container => container.State == "running").Select((container, index) => new ContainerStats(
                    container.Id,
                    container.Name,
                    new[] { 12.4, 3.1, 0.6, 61.8 }[index % 4],
                    new[] { 214L, 1380, 48, 512 }[index % 4] * 1024 * 1024,
                    16L * 1024 * 1024 * 1024,
                    new[] { 1.3, 8.4, 0.3, 3.1 }[index % 4])),
            ]);
        }

        public Task<ContainerExit> GetExitAsync(string containerId, TimeSpan window, CancellationToken cancellationToken) =>
            Task.FromResult(new ContainerExit(_exits.GetValueOrDefault(containerId), WasRequested: false, OutOfMemory: false));

        public async IAsyncEnumerable<LogLine> StreamLogsAsync(string containerId, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var start = new DateTimeOffset(2026, 12, 3, 9, 41, 7, TimeSpan.Zero);
            for (var index = 0; index < 60; index++)
            {
                var isError = index % 9 == 7;
                var text = isError
                    ? $"upstream payment-worker timed out after 5000 ms (request 4f{index:x2}a)"
                    : index % 4 == 0
                        ? $"GET /api/v1/orders/{4200 + index} 200 in {7 + (index % 13)} ms, request id 4f{index:x2}a, user-agent Mozilla/5.0 (X11; Linux x86_64)"
                        : $"request 4f{index:x2}a handled in {3 + (index % 11)} ms";
                yield return new LogLine(start.AddMilliseconds(index * 137), text, isError);
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public Task StartAsync(string containerId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(string containerId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RestartAsync(string containerId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeScanner(ScannerKind kind) : IImageScanner, IImageInventory
    {
        public Task<ScannerInfo?> DetectAsync(CancellationToken cancellationToken) => kind switch
        {
            ScannerKind.Missing => Task.FromResult<ScannerInfo?>(null),
            ScannerKind.Failed => Task.FromException<ScannerInfo?>(new ScannerException(
                "The system could not be asked for its scanner.",
                "ssh: connect to host web-01.example.org port 22: Connection refused")),
            ScannerKind.Checking => new TaskCompletionSource<ScannerInfo?>().Task,
            _ => Task.FromResult<ScannerInfo?>(new ScannerInfo("Trivy", "0.66.0", DateTimeOffset.Now.AddDays(-5))),
        };

        Task<IReadOnlyList<ImageDetails>> IImageInventory.ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ImageDetails>>(kind == ScannerKind.NoImages
                ? []
                :
                [
                    Image("1", "ghcr.io/acme/api-gateway:2.4.1", own: true, "node:22-bookworm-slim"),
                    Image("2", "postgres:16.4-alpine"),
                    Image("3", "redis:7.4-alpine"),
                    Image("4", "ghcr.io/acme/payment-worker:1.9.0", own: true),
                    Image("5", "nginx:1.27"),
                ]);

        // The fourth image cannot be scanned and the fifth is still waiting for its turn.
        public Task<IReadOnlyList<Vulnerability>> ScanAsync(string imageId, CancellationToken cancellationToken) =>
            imageId == "sha256:4"
                ? Task.FromException<IReadOnlyList<Vulnerability>>(new ScannerException("The scan failed.", "unable to find the image in the local store"))
                : new TaskCompletionSource<IReadOnlyList<Vulnerability>>().Task;

        public Task UpdateDatabaseAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ScannerInfo> InstallAsync(CancellationToken cancellationToken) => Task.FromResult(new ScannerInfo("Trivy", "0.66.0", null));

        private static ImageDetails Image(string id, string name, bool own = false, string? baseImage = null) =>
            new($"sha256:{id}", name, own, baseImage, new HashSet<string>());
    }

    private sealed class Scans : IScanStore
    {
        public StoredScans Load(string sourceId)
        {
            var now = DateTimeOffset.Now;
            var scans = new StoredScans { LastFullScan = now };
            scans.Images["sha256:1"] = Scan(
                now.AddHours(-3),
                Finding("CVE-2025-15467", VulnerabilitySeverity.Critical, "libssl3", "3.0.15-1~deb12u1", "3.0.18-1~deb12u2"),
                Finding("CVE-2025-49794", VulnerabilitySeverity.Critical, "libxml2", "2.9.14+dfsg-1.3", "2.9.14+dfsg-1.3~deb12u3"),
                Finding("CVE-2025-6965", VulnerabilitySeverity.High, "libsqlite3-0", "3.40.1-2", "3.40.1-2+deb12u2"),
                Finding("GHSA-pxg6-pf52-xh8x", VulnerabilitySeverity.High, "cookie", "0.6.0", "0.7.0"),
                Finding("CVE-2025-1111", VulnerabilitySeverity.Medium, "zlib1g", "1.2.13", "1.3.1"));
            scans.Images["sha256:2"] = Scan(
                now.AddHours(-3),
                Finding("CVE-2025-8714", VulnerabilitySeverity.High, "postgresql", "16.4-r0", "16.10-r0"));
            scans.Images["sha256:3"] = Scan(now.AddDays(-1));
            return scans;
        }

        public void Save(string sourceId, StoredScans scans)
        {
        }

        private static StoredImageScan Scan(DateTimeOffset at, params Vulnerability[] vulnerabilities) =>
            new() { ScannedAt = at, Vulnerabilities = [.. vulnerabilities] };

        private static Vulnerability Finding(string id, VulnerabilitySeverity severity, string package, string installed, string? fixedIn) =>
            new(id, severity, package, installed, fixedIn, "A crafted input makes the library read beyond its buffer.", $"https://example.org/{id}", null);
    }

    private sealed class Shells : IDockerShellFactory
    {
        public IDockerShell ForLocal(Func<string?> distribution) => new Shell(new ShellResult(0, """{"Version":"0.66.0"}""", string.Empty));

        // The other machines have no scanner yet, so installing one is offered.
        public IDockerShell ForHost(DockerHost host, string? password = null) => new Shell(new ShellResult(127, string.Empty, string.Empty));

        private sealed class Shell(ShellResult result) : IDockerShell
        {
            public Task<ShellResult> RunAsync(string script, CancellationToken cancellationToken) => Task.FromResult(result);
        }
    }

    private sealed class Store(DockerWidgetSettings settings) : IWidgetSettingsStore
    {
        public T Load<T>(string widgetId)
            where T : class, new() => settings as T ?? new T();

        public void Save<T>(string widgetId, T value)
            where T : class
        {
        }
    }

    private sealed class State : IOverlayState
    {
        public bool IsVisible => true;

        public bool IsPanelOpen => true;

        public string PanelHotkeyText => "Ctrl+Alt+M";

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class Commands : IOverlayCommands
    {
        public void OpenSettings()
        {
        }

        public void OpenUrl(Uri url)
        {
        }
    }
}

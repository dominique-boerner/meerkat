using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Overlay;
using Meerkat.App.SettingsUi;
using Meerkat.Platform;
using Meerkat.Ssh;
using Meerkat.Tests.App;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;
using Meerkat.Tests.Notes;
using Meerkat.Tests.Server;
using Meerkat.Views.Tests.Git;
using Meerkat.Views.Tests.Notes;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.Security;
using Meerkat.Widgets.Docker.Settings;
using Meerkat.Widgets.Docker.ViewModels;
using Meerkat.Widgets.Docker.Views;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Git.ViewModels;
using Meerkat.Widgets.Git.Views;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;

namespace Meerkat.Views.Tests;

/// <summary>
/// The pictures of the documentation: the windows of Meerkat as they are, with sample data, in the
/// dark and in the light look. Set MEERKAT_DOCS_PICTURES to a folder, usually docs/images, and the
/// tests write them there; without it they only prove that every scene can still be shown.
/// </summary>
public class DocsPicturesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 14, 32, 0, TimeSpan.Zero);
    private static readonly ScreenInfo Monitor = new("Test", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1, IsPrimary: true);

    public static TheoryData<string> Looks => ["dark", "light"];

    [Theory]
    [MemberData(nameof(Looks))]
    public Task StatusBar_NamesWhatBroke(string look) => Headless.Run(() =>
    {
        var viewModel = new StatusBarViewModel();
        viewModel.Update(
            [
                Snapshot("Docker", "7/8", WidgetSeverity.Ok, ""),
                Snapshot("Server", "3/3", WidgetSeverity.Ok, ""),
                Snapshot("Services", "5/5", WidgetSeverity.Ok, ""),
                Snapshot("Git", "4/5", WidgetSeverity.Error, "", new WidgetAlert(WidgetSeverity.Error, "Pipeline failed", "shop-core · main · test", Now.AddMinutes(-4))
                {
                    Action = new WidgetAlertAction("Retry", "retry"),
                }),
            ],
            Now,
            "Ctrl+Alt+M",
            null);
        var window = new StatusBarWindow(new NoOverlayWindows()) { DataContext = viewModel };
        window.SetWorkingArea(Monitor.WorkingArea);
        window.Reveal();

        Picture(window, "status-bar", look);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public Task ActionSearch_AsksWhichContainer(string look) => Headless.Run(() =>
    {
        var restart = new WidgetAction
        {
            Id = "restart",
            Title = "Restart container",
            TargetPrompt = "Choose a container",
            Targets = () =>
            [
                new WidgetActionTargetGroup("This computer", [new("shop-redis", "shop-redis", "running", WidgetSeverity.Ok), new("shop-api", "shop-api", "running", WidgetSeverity.Ok)]),
                new WidgetActionTargetGroup("web-1", [new("shop-postgres", "shop-postgres", "exited · 137", WidgetSeverity.Error)]),
                new WidgetActionTargetGroup("backup-1", [new("proxy", "proxy", "running", WidgetSeverity.Ok, "This machine is read-only")]),
            ],
            Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
        };
        var window = new ActionPaletteWindow(
            new ActionPaletteViewModel(
                [
                    new PaletteAction("docker", "Docker", "", restart),
                    new PaletteAction("docker", "Docker", "", Simple("logs", "Show container logs")),
                    new PaletteAction("git", "Git", "", Simple("retry", "Run failed pipeline again")),
                    new PaletteAction("server", "Server", "", Simple("terminal", "Open terminal")),
                ],
                []),
            new NoOverlayWindows());
        window.Open(Monitor);
        Headless.Settle(window);
        window.Type("rest");
        window.Press(Key.Enter);

        Picture(window, "action-search", look);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public Task Git_ExplainsARunThatFailed(string look) => Headless.Run(() =>
    {
        var factory = new FakeGitProviderFactory();
        var store = new GitSettingsStore();
        var secrets = new InMemorySecretStore();
        var provider = factory.Providers[GitProviderKind.GitLab];
        var now = DateTimeOffset.Now;
        var core = new GitProject("1", "shop/core");
        var web = new GitProject("2", "shop/web");
        var api = new GitProject("3", "shop/api");
        provider.Runs.Add(new PipelineRun(core, "412", "#412", "main", null, PipelineStatus.Failed, now.AddMinutes(-4), now.AddMinutes(-9), "https://example.com/412"));
        provider.Runs.Add(new PipelineRun(core, "409", "#409", "release/2.1", null, PipelineStatus.Success, now.AddHours(-1), now.AddHours(-1), "https://example.com/409"));
        provider.Runs.Add(new PipelineRun(web, "233", "#233", "main", null, PipelineStatus.Success, now.AddHours(-3), now.AddHours(-3), "https://example.com/233"));
        provider.Runs.Add(new PipelineRun(api, "97", "#97", "main", null, PipelineStatus.Running, now.AddMinutes(-1), now.AddMinutes(-2), "https://example.com/97"));
        provider.Runs.Add(new PipelineRun(api, "95", "#95", "feature/search", null, PipelineStatus.Success, now.AddHours(-5), now.AddHours(-5), "https://example.com/95"));
        provider.Stages["412"] = [new("build", PipelineStatus.Success, null), new("test", PipelineStatus.Failed, "https://example.com/log"), new("deploy", PipelineStatus.Canceled, null)];
        provider.ReviewRequests.Add(new ChangeRequest("shop/core", "!58", "Search by article number", "Kim", now, "https://example.com/mr"));
        provider.ReviewRequests.Add(new ChangeRequest("shop/web", "!21", "Cart keeps its place", "Alex", now, "https://example.com/mr"));
        secrets.Write(store.Git.SecretKey, "token");
        var model = new GitWidgetViewModel(factory, new GitSettingsSource(store, secrets), new FakeOverlay(), new FakeOverlay(), TimeProvider.System, null);
        var view = new GitWidgetView { DataContext = model };
        var window = Page(view, 640, 380);
        model.Start();
        model.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();

        Picture(window, "git", look);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public Task Docker_ListsTheContainersOfEveryMachine(string look) => Headless.Run(() =>
    {
        var window = Page(new DockerWidgetView { DataContext = Docker(new NoScanner(), new NoScanner()) }, 640, 400);

        Picture(window, "docker", look);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public Task Docker_SaysWhichImagesHaveKnownHoles(string look) => Headless.Run(() =>
    {
        var widget = Docker(new Findings(), new Findings());
        var window = Page(new DockerWidgetView { DataContext = widget }, 640, 450);
        widget.ShowSecurityCommand.Execute(null);

        Picture(window, "docker-security", look);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public Task Notes_KeepTasksAndQuickNotes(string look) => Headless.Run(() =>
    {
        var store = new InMemoryNoteStore();
        store.Write("Release 2.1", "# Release 2.1\n\nWhat has to be done before the tag.\n\n- [x] Changelog\n- [x] Migration tried on a copy of production\n- [ ] Tell support about the new search\n\nThe steps are in [[Deploy checklist]].\n");
        store.Write("Deploy checklist", "# Deploy checklist\n\n1. Tag\n2. Watch the pipeline\n");
        store.Write("Ideas", "# Ideas\n\nSearch by article number.\n");
        var model = new NotesWidgetViewModel(store, new NotesSettingsSource(new NotesSettingsStore()), new ManualTimeProvider(new DateTime(2026, 12, 10, 14, 32, 0)));
        model.Start();
        model.Open("Release 2.1");
        var window = Page(new NotesWidgetView { DataContext = model }, 640, 420);

        Picture(window, "notes", look);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public Task Settings_AreRowsWithALineThatSaysWhatTheyDo(string look) => Headless.Run(() =>
    {
        using var updates = new UpdateTestContext("2.8.0");
        var store = new FakeStore();
        var machines = new MachinesPageViewModel(new MachineRegistry(store, store), new FakeSshClient(), ["web-1"]);
        WidgetPageViewModel Widget(string id, string title) => new(id, title, isEnabled: true, new TextBlock());
        var viewModel = new SettingsViewModel(
            updates.Settings,
            [new MonitorOption(null, "Primary monitor")],
            [Widget("docker", "Docker"), Widget("git", "Git"), Widget("server", "Server"), Widget("services", "Services"), Widget("notes", "Notes")],
            updates.ViewModel,
            machines,
            []);
        var window = new SettingsWindow { DataContext = viewModel };
        window.Show();

        Picture(window, "settings", look);
        window.Close();
    });

    // A page of a widget as the panel shows it: on the surface of the panel, with its corners.
    private static Window Page(Control view, double width, double height)
    {
        var surface = new Border { Child = view, CornerRadius = new CornerRadius(12), ClipToBounds = true };
        surface[!Border.BackgroundProperty] = surface.GetResourceObservable("Overlay.SurfaceSolid").ToBinding();
        var window = new Window
        {
            Content = surface,
            Width = width,
            Height = height,
            Background = Avalonia.Media.Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
        };
        window.Show();
        Headless.Settle(window);
        return window;
    }

    // The Docker page with the containers of this computer and of one machine that is only read.
    private static DockerWidgetViewModel Docker(IImageScanner scanner, IImageInventory inventory)
    {
        var machine = new SshMachine { Id = "web-1", Name = "web-1", Address = "web-1.example.org" };
        var settings = new DockerWidgetSettings { CustomListIntervalSeconds = 3600, CustomStatsIntervalSeconds = 3600 };
        settings.RemoteHosts = [DockerHost.From(machine, new DockerMachineUse(), 3600)];
        var store = new InMemoryWidgetSettingsStore();
        store.Save("docker", settings);
        var source = new DockerSettingsSource(store);
        var state = new FakeOverlayState();
        state.Set(isVisible: true);
        var commands = new FakeOverlayCommands();
        var security = new SecurityViewModel(
            source,
            (host, _) => new SecuritySourceViewModel(
                scanner,
                inventory,
                new NoScans(),
                source,
                new SecuritySourceOptions(host?.Id ?? ContainerSourceOptions.LocalId, () => host?.DisplayName ?? "This computer", host is not null),
                state,
                TimeProvider.System),
            commands,
            TimeProvider.System);
        var local = new FakeContainerProvider();
        local.Containers.Add(new ContainerInfo("c1", "shop-api", "shop/api:2.1", "running", "Up 2 hours"));
        local.Containers.Add(new ContainerInfo("c2", "shop-redis", "redis:7.4", "running", "Up 2 hours"));
        local.Containers.Add(new ContainerInfo("c3", "shop-mail", "mailpit:1.21", "exited", "Exited (0) 1 hour ago"));
        var remote = new FakeContainerProvider();
        remote.Containers.Add(new ContainerInfo("r1", "shop-postgres", "postgres:16", "exited", "Exited (137) 4 minutes ago"));
        remote.Containers.Add(new ContainerInfo("r2", "proxy", "caddy:2.8", "running", "Up 3 weeks"));
        var widget = new DockerWidgetViewModel(local, state, commands, source, TimeProvider.System, _ => remote, security);
        widget.Start();
        return widget;
    }

    /// <summary>A system with a scanner and three images, two of them with known vulnerabilities.</summary>
    private sealed class Findings : IImageScanner, IImageInventory
    {
        public Task<ScannerInfo?> DetectAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ScannerInfo?>(new ScannerInfo("Trivy", "0.58", null));

        public Task<IReadOnlyList<ImageDetails>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ImageDetails>>(
            [
                new ImageDetails("sha256:1", "postgres:16", false, null, new HashSet<string>()),
                new ImageDetails("sha256:2", "shop/api:2.1", true, "node:22", new HashSet<string>()),
                new ImageDetails("sha256:3", "redis:7.4", false, null, new HashSet<string>()),
            ]);

        public Task<IReadOnlyList<Vulnerability>> ScanAsync(string imageId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Vulnerability>>(imageId switch
            {
                "sha256:1" =>
                [
                    new Vulnerability("CVE-2025-1094", VulnerabilitySeverity.Critical, "zlib", "1.2.13", "1.3.1", "Heap overflow while inflating", "https://example.org/1", null),
                    new Vulnerability("CVE-2025-0725", VulnerabilitySeverity.High, "libcurl", "8.5.0", "8.12.0", "Integer overflow in gzip decoding", "https://example.org/2", null),
                ],
                "sha256:2" => [new Vulnerability("CVE-2025-2291", VulnerabilitySeverity.High, "openssl", "3.0.13", "3.0.16", "Timing side channel in ECDSA", "https://example.org/3", null)],
                _ => [],
            });

        public Task UpdateDatabaseAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ScannerInfo> InstallAsync(CancellationToken cancellationToken) => Task.FromResult(new ScannerInfo("Trivy", "0.58", null));
    }

    private sealed class NoScanner : IImageScanner, IImageInventory
    {
        public Task<ScannerInfo?> DetectAsync(CancellationToken cancellationToken) => Task.FromResult<ScannerInfo?>(null);

        public Task<IReadOnlyList<ImageDetails>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ImageDetails>>([]);

        public Task<IReadOnlyList<Vulnerability>> ScanAsync(string imageId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Vulnerability>>([]);

        public Task UpdateDatabaseAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ScannerInfo> InstallAsync(CancellationToken cancellationToken) => Task.FromResult(new ScannerInfo("Trivy", "1", null));
    }

    private sealed class NoScans : IScanStore
    {
        public StoredScans Load(string sourceId) => new();

        public void Save(string sourceId, StoredScans scans)
        {
        }
    }

    private static WidgetAction Simple(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
    };

    private static WidgetSnapshot Snapshot(string label, string summary, WidgetSeverity severity, string icon, params WidgetAlert[] alerts) =>
        new(new WidgetStatus(label, summary, severity), alerts, WidgetId: label.ToLowerInvariant(), Icon: icon);

    // Twice the size of the window, so that the picture is sharp where it is shown smaller.
    internal static void Picture(Window window, string name, string look)
    {
        window.RequestedThemeVariant = look == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
        Headless.Settle(window);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);

        if (Environment.GetEnvironmentVariable("MEERKAT_DOCS_PICTURES") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            using var file = File.Create(Path.Combine(folder, $"{name}-{look}.png"));
            frame.Save(file, new PngBitmapEncoderOptions());
        }
    }
}

using Avalonia.Controls;
using Avalonia.VisualTree;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.Security;
using Meerkat.Widgets.Docker.Settings;
using Meerkat.Widgets.Docker.ViewModels;
using Meerkat.Widgets.Docker.Views;

namespace Meerkat.Views.Tests.Docker;

/// <summary>
/// What only shows when the views run: bindings from inside templates and popups, what is visible when,
/// and what a click reaches.
/// </summary>
public sealed class DockerViewTests
{
    private static readonly SshMachine Build = new() { Id = "build", Name = "build", Address = "build.example.org" };

    [Fact]
    public Task TheButtonsOfARow_ReachTheSourceTheRowBelongsTo() => Headless.Run(() =>
    {
        var page = new Page();
        var window = Headless.Show(page.View);

        Headless.Click(window, Headless.WithTip(window, "Stop"));
        Headless.Click(window, Headless.WithTip(window, "Restart"));
        Assert.Equal(["stop c1", "restart c1"], page.Provider.Actions);

        Headless.Click(window, Headless.WithTip(window, "Start"));
        Assert.Equal("start c2", page.Provider.Actions[^1]);

        Headless.Click(window, Headless.WithTip(window, "Show logs"));
        Assert.Equal("db", page.Widget.LogPanel?.ContainerName);
    });

    [Fact]
    public Task AReadOnlySource_OffersNothingButItsLogs() => Headless.Run(() =>
    {
        var page = new Page(remote: true);
        var window = Headless.Show(page.View);

        var sections = Headless.Visible<ContainerSourceView>(window).ToList();
        Assert.Equal(2, sections.Count);
        var tips = Headless.Visible<Button>(sections[1]).Select(button => ToolTip.GetTip(button) as string).ToList();
        Assert.DoesNotContain("Stop", tips);
        Assert.DoesNotContain("Start", tips);
        Assert.DoesNotContain("Restart", tips);
        Assert.Contains("Show logs", tips);
        Assert.Contains(Headless.Visible<TextBlock>(sections[1]), text => text.Text == "read-only");
        Assert.DoesNotContain(Headless.Visible<TextBlock>(sections[0]), text => text.Text == "read-only");
    });

    [Fact]
    public Task TheLog_TakesRoomOnlyWhileItIsOpenOnTheContainersTab() => Headless.Run(() =>
    {
        var page = new Page();
        var window = Headless.Show(page.View);
        var layout = page.View.FindControl<Grid>("Layout")!;
        var log = page.View.FindControl<DockPanel>("LogArea")!;
        Assert.False(log.IsVisible);
        Assert.Equal(0, layout.RowDefinitions[2].ActualHeight);

        var source = page.Widget.Sources[0];
        source.ShowLogsCommand.Execute(source.Containers[0]);
        Headless.Settle(window);
        Assert.True(log.IsVisible);
        Assert.Equal(1.4, layout.RowDefinitions[2].ActualHeight / layout.RowDefinitions[1].ActualHeight, 0.1);

        page.Widget.ShowSecurityCommand.Execute(null);
        Headless.Settle(window);
        Assert.False(log.IsVisible);
        Assert.Equal(0, layout.RowDefinitions[2].ActualHeight);

        page.Widget.ShowContainersCommand.Execute(null);
        source.CloseLogsCommand.Execute(null);
        Headless.Settle(window);
        Assert.False(log.IsVisible);
        Assert.Equal(0, layout.RowDefinitions[2].ActualHeight);
    });

    [Fact]
    public Task TheListOfMachines_AddsTheOneClicked() => Headless.Run(() =>
    {
        var model = new DockerSettingsPageViewModel(new DockerWidgetSettings(), [Build]);
        var view = new DockerSettingsView { DataContext = model };
        var window = Headless.Show(view);
        var button = view.FindControl<Avalonia.Controls.Primitives.ToggleButton>("AddMachineButton")!;

        Headless.Click(window, button);
        Assert.True(model.IsPickerOpen);
        var entry = Headless.Visible<Button>(window).Single(candidate =>
            candidate.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "build.example.org"));
        Headless.Click(window, entry);

        Assert.Equal("build", Assert.Single(model.Machines).Name);
        Assert.False(model.IsPickerOpen);

        // Nothing is left to add: the row says so where the button was.
        Headless.Settle(window);
        Assert.False(button.IsEffectivelyVisible);
        Assert.Contains(Headless.Visible<TextBlock>(window), text => text.Text == "Every machine is listed already. Enter more on the Machines page.");
    });

    [Fact]
    public Task ShowingTheSection_ChangesNothing() => Headless.Run(() =>
    {
        var settings = new DockerWidgetSettings { Refresh = RefreshRate.Economical, Distribution = "Debian", Machines = [new DockerMachineUse { MachineId = Build.Id, ScanImages = true }] };
        settings.Security.ReportFrom = ReportThreshold.High;
        var model = new DockerSettingsPageViewModel(settings, [Build]);
        var changes = 0;
        model.Changed += (_, _) => changes++;

        var window = Headless.Show(new DockerSettingsView { DataContext = model });

        // The machine is a row of the card, with what the widget may do there.
        Assert.Contains(Headless.Visible<TextBlock>(window), text => text.Text == "MACHINES");
        Assert.Contains(Headless.Visible<TextBlock>(window), text => text.Text == "This computer");
        Assert.Contains(Headless.Visible<TextBlock>(window), text => text.Text == "build.example.org");
        Assert.Contains(Headless.Visible<TextBlock>(window), text => text.Text == "read-only · scanned");

        // Taking the page away, as when another one is chosen, must not change anything either.
        window.Content = null;
        Headless.Settle(window);
        Assert.Equal(0, changes);
        Assert.Equal(("Debian", RefreshRate.Economical, ReportThreshold.High), (model.ToSettings().Distribution, model.ToSettings().Refresh, model.ToSettings().Security.ReportFrom));
        Assert.True(Assert.Single(model.ToSettings().Machines).ScanImages);
    });

    [Fact]
    public Task AMachineAndAnIgnoredVulnerability_CanBeTakenOffTheList() => Headless.Run(() =>
    {
        var settings = new DockerWidgetSettings { Machines = [new DockerMachineUse { MachineId = Build.Id }] };
        settings.Security.Ignored.Add(new IgnoredVulnerability { Id = "CVE-2024-1", Package = "zlib" });
        var model = new DockerSettingsPageViewModel(settings, [Build]);
        var window = Headless.Show(new DockerSettingsView { DataContext = model }, height: 900);

        Headless.Click(window, WithContent(window, "Edit"));
        Headless.Click(window, WithContent(window, "Remove"));
        Assert.Empty(model.Machines);

        Headless.Click(window, WithContent(window, "Ignored vulnerabilities (1)"));
        Headless.Click(window, WithContent(window, "Restore"));
        Assert.Empty(model.Ignored);
    });

    [Fact]
    public Task AnImage_ShowsItsVulnerabilities_WhichCanBeOpenedAndIgnored() => Headless.Run(() =>
    {
        var page = new Page(scanner: new OneFinding());
        var window = Headless.Show(page.View);
        page.Widget.ShowSecurityCommand.Execute(null);
        Headless.Settle(window);
        var table = Headless.Visible<SecurityView>(window).Single().FindControl<StackPanel>("Selection")!;
        Assert.False(table.IsVisible);

        var image = Headless.Visible<Button>(window).Single(button => button.Classes.Contains("image"));
        Headless.Click(window, image);
        Assert.True(table.IsVisible);
        Assert.Contains("selected", image.Classes);

        var id = Headless.Visible<TextBlock>(table).Single(text => text.Text == "CVE-2025-1");
        Headless.Click(window, id.FindAncestorOfType<Button>()!);
        Assert.Equal("https://example.org/CVE-2025-1", Assert.Single(page.Commands.OpenedUrls).AbsoluteUri);

        Headless.Click(window, Headless.WithTip(window, "Ignore this vulnerability"));
        Assert.Equal("CVE-2025-1", Assert.Single(page.Settings.Current.Security.Ignored).Id);
        Assert.DoesNotContain(Headless.Visible<TextBlock>(table), text => text.Text == "CVE-2025-1");
    });

    private static Button WithContent(Window window, string content) =>
        Headless.Visible<Button>(window).Single(button => button.Content as string == content);

    /// <summary>The Docker page with a running and a stopped container, here and optionally on another machine.</summary>
    private sealed class Page
    {
        public Page(bool remote = false, OneFinding? scanner = null)
        {
            // Asked once and then not again for as long as a test takes.
            var settings = new DockerWidgetSettings { CustomListIntervalSeconds = 3600, CustomStatsIntervalSeconds = 3600 };
            if (remote)
            {
                settings.RemoteHosts = [DockerHost.From(Build, new DockerMachineUse(), 3600)];
            }

            var store = new InMemoryWidgetSettingsStore();
            store.Save("docker", settings);
            var source = new DockerSettingsSource(store);
            var state = new FakeOverlayState();
            state.Set(isVisible: true);
            Settings = source;
            var commands = Commands = new FakeOverlayCommands();
            var security = new SecurityViewModel(
                source,
                (host, _) => new SecuritySourceViewModel(
                    (IImageScanner?)scanner ?? new NoScanner(),
                    (IImageInventory?)scanner ?? new NoScanner(),
                    new NoScans(),
                    source,
                    new SecuritySourceOptions(host?.Id ?? ContainerSourceOptions.LocalId, () => host?.DisplayName ?? "This computer", host is not null),
                    state,
                    TimeProvider.System),
                commands,
                TimeProvider.System);
            Provider = Containers();
            Widget = new DockerWidgetViewModel(Provider, state, commands, source, TimeProvider.System, _ => Containers(), security);
            Widget.Start();
            View = new DockerWidgetView { DataContext = Widget };
        }

        public FakeContainerProvider Provider { get; }

        public DockerSettingsSource Settings { get; }

        public FakeOverlayCommands Commands { get; }

        public DockerWidgetViewModel Widget { get; }

        public DockerWidgetView View { get; }

        private static FakeContainerProvider Containers()
        {
            var provider = new FakeContainerProvider();
            provider.Containers.Add(new ContainerInfo("c1", "db", "postgres:16", "running", "Up 2 hours"));
            provider.Containers.Add(new ContainerInfo("c2", "web", "nginx:1.27", "exited", "Exited (0) 1 hour ago"));
            return provider;
        }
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

    /// <summary>A system with a scanner, one image and one grave vulnerability in it.</summary>
    private sealed class OneFinding : IImageScanner, IImageInventory
    {
        public Task<ScannerInfo?> DetectAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ScannerInfo?>(new ScannerInfo("Trivy", "1", null));

        public Task<IReadOnlyList<ImageDetails>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ImageDetails>>([new ImageDetails("sha256:1", "postgres:16", false, null, new HashSet<string>())]);

        public Task<IReadOnlyList<Vulnerability>> ScanAsync(string imageId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Vulnerability>>(
                [new Vulnerability("CVE-2025-1", VulnerabilitySeverity.Critical, "zlib", "1.0", "1.1", "A hole", "https://example.org/CVE-2025-1", null)]);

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
}

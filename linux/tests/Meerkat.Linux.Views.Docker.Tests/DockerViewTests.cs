using Avalonia.Controls;
using Avalonia.VisualTree;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.Security;
using Meerkat.Widgets.Docker.Settings;
using Meerkat.Widgets.Docker.ViewModels;
using Meerkat.Widgets.Docker.Views;

namespace Meerkat.Linux.Views.Docker.Tests;

/// <summary>
/// What only shows when the views run: bindings from inside templates and popups, what is visible when,
/// and the wording a user of Linux gets to see.
/// </summary>
public sealed class DockerViewTests
{
    private static readonly SshMachine Build = new() { Id = "build", Name = "build", Address = "build.example.org" };

    [Fact]
    public Task TheButtonsOfARow_ReachTheSourceTheRowBelongsTo() => Headless.RunAsync(() =>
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
    public Task AReadOnlySource_OffersNothingButItsLogs() => Headless.RunAsync(() =>
    {
        var page = new Page(remote: true);
        var window = Headless.Show(page.View);

        var sections = Headless.Shown<ContainerSourceView>(window).ToList();
        Assert.Equal(2, sections.Count);
        var tips = Headless.Shown<Button>(sections[1]).Select(button => ToolTip.GetTip(button) as string).ToList();
        Assert.DoesNotContain("Stop", tips);
        Assert.DoesNotContain("Start", tips);
        Assert.DoesNotContain("Restart", tips);
        Assert.Contains("Show logs", tips);
        Assert.Contains(Headless.Shown<TextBlock>(sections[1]), text => text.Text == "read-only");
        Assert.DoesNotContain(Headless.Shown<TextBlock>(sections[0]), text => text.Text == "read-only");
    });

    [Fact]
    public Task TheLog_TakesRoomOnlyWhileItIsOpenOnTheContainersTab() => Headless.RunAsync(() =>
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
    public Task TheListOfMachines_AddsTheOneClicked() => Headless.RunAsync(() =>
    {
        var model = new DockerSettingsPageViewModel(new DockerWidgetSettings(), [Build]);
        var view = new DockerSettingsView { DataContext = model };
        var window = Headless.Show(view);
        var button = view.FindControl<Avalonia.Controls.Primitives.ToggleButton>("AddMachineButton")!;

        Headless.Click(window, button);
        Assert.True(model.IsPickerOpen);
        var entry = Headless.Shown<Button>(window).Single(candidate =>
            candidate.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "build.example.org"));
        Headless.Click(window, entry);

        Assert.Equal("build", Assert.Single(model.Machines).Name);
        Assert.False(model.IsPickerOpen);
        Assert.False(button.IsEffectivelyEnabled);
        Assert.Equal("Every machine is listed already. Enter more on the Machines page.", ToolTip.GetTip(button));
    });

    [Fact]
    public Task ShowingTheSettings_ChangesNothing() => Headless.RunAsync(() =>
    {
        var settings = new DockerWidgetSettings { Refresh = RefreshRate.Economical, Distribution = "Debian" };
        settings.Security.ReportFrom = ReportThreshold.High;
        var model = new DockerSettingsPageViewModel(settings, [Build]);
        var changes = 0;
        model.Changed += (_, _) => changes++;

        var view = new DockerSettingsView { DataContext = model };
        var window = Headless.Show(view);

        Assert.Equal(0, changes);
        Assert.Equal("Debian", model.ToSettings().Distribution);
        Assert.Equal(ReportThreshold.High, model.ToSettings().Security.ReportFrom);
        Assert.Contains(Headless.Shown<TextBlock>(view.FindControl<ComboBox>("Threshold")!), text => text.Text == "High and critical");

        var fast = Headless.Shown<RadioButton>(window).Single(radio => radio.Content as string == "Fast");
        Headless.Click(window, fast);
        Assert.Equal(RefreshRate.Fast, model.Refresh);
        Assert.Equal(1, changes);

        // Taking the page away, as when another one is chosen, must not empty a choice either.
        window.Content = null;
        Headless.Settle(window);
        Assert.Equal(ReportThreshold.High, model.ToSettings().Security.ReportFrom);
        Assert.Equal("Debian", model.ToSettings().Distribution);
        Assert.Equal(1, changes);
    });

    [Fact]
    public Task AMachineAndAnIgnoredVulnerability_CanBeTakenOffTheList() => Headless.RunAsync(() =>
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
    public Task AnImage_ShowsItsVulnerabilities_WhichCanBeOpenedAndIgnored() => Headless.RunAsync(() =>
    {
        var page = new Page(scanner: new OneFinding());
        var window = Headless.Show(page.View);
        page.Widget.ShowSecurityCommand.Execute(null);
        Headless.Settle(window);
        var table = Headless.Shown<SecurityView>(window).Single().FindControl<StackPanel>("Selection")!;
        Assert.False(table.IsVisible);

        var image = Headless.Shown<Button>(window).Single(button => button.Classes.Contains("image"));
        Headless.Click(window, image);
        Assert.True(table.IsVisible);
        Assert.Contains("selected", image.Classes);

        var id = Headless.Shown<TextBlock>(table).Single(text => text.Text == "CVE-2025-1");
        Headless.Click(window, id.FindAncestorOfType<Button>()!);
        Assert.Equal("https://example.org/CVE-2025-1", Assert.Single(page.Commands.OpenedUrls).AbsoluteUri);

        Headless.Click(window, Headless.WithTip(window, "Ignore this vulnerability"));
        Assert.Equal("CVE-2025-1", Assert.Single(page.Settings.Current.Security.Ignored).Id);
        Assert.DoesNotContain(Headless.Shown<TextBlock>(table), text => text.Text == "CVE-2025-1");
    });

    private static Button WithContent(Window window, string content) =>
        Headless.Shown<Button>(window).Single(button => button.Content as string == content);

    [Fact]
    public Task NothingOfWindowsOrWsl_IsToBeSeen() => Headless.RunAsync(() =>
    {
        var settings = new DockerSettingsPageViewModel(new DockerWidgetSettings { Distribution = "Debian" }, [Build]);
        settings.AddMachineCommand.Execute(Build);
        var page = new Page(remote: true);
        var source = page.Widget.Sources[0];
        source.ShowLogsCommand.Execute(source.Containers[0]);

        var texts = Texts(new DockerSettingsView { DataContext = settings })
            .Concat(Texts(page.View))
            .Concat(Texts(new DockerHeaderView { DataContext = page.Widget }))
            .ToList();
        page.Widget.ShowSecurityCommand.Execute(null);
        texts.AddRange(Texts(new DockerWidgetView { DataContext = page.Widget }));

        // That the texts were found at all.
        Assert.Contains("THIS COMPUTER", texts);
        Assert.Contains("docker logs -f --tail 200 db", texts);
        Assert.Contains("Scan now", texts);
        Assert.DoesNotContain(texts, text => text.Contains("WSL", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(texts, text => text.Contains("Windows", StringComparison.OrdinalIgnoreCase));
    });

    /// <summary>Every text and tooltip a view shows.</summary>
    private static List<string> Texts(Control view)
    {
        var window = view.Parent as Window ?? Headless.Show(view);
        Headless.Settle(window);
        var texts = new List<string>();
        foreach (var control in Headless.Shown<Control>(window))
        {
            if (control is TextBlock { Text: { } text })
            {
                texts.Add(text);
            }

            if (ToolTip.GetTip(control) is string tip)
            {
                texts.Add(tip);
            }
        }

        return texts;
    }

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

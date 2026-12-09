using System.IO;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Tests.Git;
using Meerkat.Tests.Server;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.Security;
using Meerkat.Widgets.Docker.Settings;

namespace Meerkat.Tests.Docker;

/// <summary>The settings of the Docker widget, and the file earlier scans are kept in.</summary>
public sealed class DockerSettingsPageTests : IDisposable
{
    private static readonly SshMachine Build = new() { Name = "build", Address = "build.example.org", User = "ci" };
    private static readonly SshMachine Prod = new() { Name = "prod", Address = "prod.example.org" };

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));
    private readonly MachineRegistry _registry = new(new InMemoryWidgetSettingsStore(), new InMemorySecretStore());

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ---- The page ----

    [Fact]
    public async Task TheDistributions_AreTheDefaultTheConfiguredOneAndThoseWslKnows()
    {
        var page = new DockerSettingsPageViewModel(new DockerWidgetSettings { Distribution = "Debian" });
        Assert.Equal([null, "Debian"], page.Distributions.Select(option => option.Name));
        Assert.Equal("Debian", page.SelectedDistribution.Name);

        // The configured one is not listed twice, also when WSL names it too.
        await page.LoadDistributionsAsync(new FakeDistributionCatalog("Ubuntu", "Debian"));
        Assert.Equal([null, "Debian", "Ubuntu"], page.Distributions.Select(option => option.Name));

        var changes = 0;
        page.Changed += (_, _) => changes++;
        page.SelectedDistribution = page.Distributions[2];
        Assert.Equal("Ubuntu", page.ToSettings().Distribution);
        page.SelectedDistribution = page.Distributions[0];
        Assert.Null(page.ToSettings().Distribution);
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task WithoutWsl_TheChoiceStaysAsItIs()
    {
        var page = new DockerSettingsPageViewModel(new DockerWidgetSettings());

        // wsl.exe is missing or refuses; the page must open all the same.
        await page.LoadDistributionsAsync(new FakeDistributionCatalog { Failure = new InvalidOperationException("wsl.exe was not found.") });

        Assert.Equal("Default distribution", Assert.Single(page.Distributions).DisplayName);
    }

    // ---- What the shell draws ----

    [Fact]
    public void ThePage_SaysWhatMostSetAtOnce_AndFoldsAwayTheDetailsOfTheScan()
    {
        var (page, _) = Page();

        var options = page.Options;

        Assert.Equal("Which containers Meerkat watches and when it warns you about images.", page.Description);
        Assert.Equal("Image scan", page.OptionsTitle);
        Assert.Equal(
            ["Scan images", "Report from"],
            options.Where(option => !option.IsAdvanced).Select(option => option.Title));
        Assert.Equal(
            ["WSL distribution", "Refresh", "Scan daily at", "Only vulnerabilities with a fix", "Do not scan this computer on battery power"],
            options.Where(option => option.IsAdvanced).Select(option => option.Title));
        Assert.All(options, option => Assert.False(string.IsNullOrEmpty(option.Hint)));

        // Nobody configured anything: nothing differs from its default.
        Assert.All(options.OfType<WidgetToggleOption>(), option => Assert.Equal(option.Default, option.Get()));
        Assert.All(options.OfType<WidgetChoiceOption>(), option => Assert.Equal(option.Default, option.Get()));
        Assert.All(options.OfType<WidgetChoiceOption>(), option => Assert.Contains(option.Choices, choice => choice.Id == option.Default));
        Assert.All(options.OfType<WidgetTextOption>(), option => Assert.Equal(option.Default, option.Get()));
    }

    [Fact]
    public void AnOption_IsStoredAtOnce_AndTheWidgetIsTold()
    {
        var (page, source) = Page();
        var told = 0;
        source.Changed += (_, _) => told++;
        var options = page.Options;

        var refresh = Choice(options, "Refresh");
        Assert.Equal(["Fast", "Normal", "Economy"], refresh.Choices.Select(choice => choice.Title));
        refresh.Set("Economical");
        Assert.Equal(RefreshRate.Economical, source.Current.Refresh);
        Assert.Equal("Economical", refresh.Get());

        var threshold = Choice(options, "Report from");
        Assert.Equal(["Critical", "High and critical", "Never"], threshold.Choices.Select(choice => choice.Title));
        threshold.Set("High");
        Assert.Equal(ReportThreshold.High, source.Current.Security.ReportFrom);

        Toggle(options, "Only vulnerabilities with a fix").Set(false);
        Toggle(options, "Do not scan this computer on battery power").Set(false);
        Assert.Equal((false, false), (source.Current.Security.OnlyFixable, source.Current.Security.SkipOnBattery));
        Assert.Equal(4, told);
    }

    [Fact]
    public void TheTimeOfTheScan_IsStoredOnceItIsOne()
    {
        var (page, source) = Page();
        var time = Assert.Single(page.Options.OfType<WidgetTextOption>());
        Assert.Equal(("Scan daily at", "12:30"), (time.Title, time.Get()));

        Assert.Equal("Enter hours and minutes, for example 12:30.", time.Set("noon"));
        Assert.Equal("12:30", source.Current.Security.DailyScanTime);
        Assert.Equal("12:30", time.Get());

        // As it is stored, whatever way it was typed.
        Assert.Null(time.Set(" 9:05 "));
        Assert.Equal("09:05", source.Current.Security.DailyScanTime);
        Assert.Equal("09:05", time.Get());
    }

    [Fact]
    public async Task TheDistribution_IsChosenAmongThoseWslKnew_WhereThereIsMoreThanOne()
    {
        var stored = new DockerWidgetSettings { Distribution = "Debian" };
        var (page, source) = Page(stored, new FakeDistributionCatalog("Ubuntu", "Debian"));
        await page.Distributions;

        var distribution = Choice(page.Options, "WSL distribution");

        Assert.Equal(["Default distribution", "Debian", "Ubuntu"], distribution.Choices.Select(choice => choice.Title));
        Assert.Equal(("Debian", string.Empty), (distribution.Get(), distribution.Default));
        Assert.Equal(LocalDocker.UsesWsl, distribution.IsAvailable!());

        distribution.Set("Ubuntu");
        Assert.Equal("Ubuntu", source.Current.Distribution);
        distribution.Set(string.Empty);
        Assert.Null(source.Current.Distribution);
    }

    [Fact]
    public async Task WithoutWsl_NoDistributionIsOffered_AndThePageOpensAllTheSame()
    {
        // wsl.exe is missing or refuses.
        var (page, _) = Page(catalog: new FakeDistributionCatalog { Failure = new InvalidOperationException("wsl.exe was not found.") });
        await page.Distributions;

        var distribution = Choice(page.Options, "WSL distribution");

        Assert.Equal("Default distribution", Assert.Single(distribution.Choices).Title);
        Assert.False(distribution.IsAvailable!());
    }

    [Fact]
    public void OpeningTheSettingsAgain_ShowsWhatIsStoredThen()
    {
        var (page, source) = Page();
        var first = Choice(page.Options, "Refresh");

        // Changed elsewhere meanwhile, as by hand in the file.
        source.Update(new DockerWidgetSettings { Refresh = RefreshRate.Fast });

        Assert.Equal("Fast", Choice(page.Options, "Refresh").Get());
        Assert.Equal("Normal", first.Get());
    }

    private static WidgetChoiceOption Choice(IReadOnlyList<WidgetOption> options, string title) =>
        options.OfType<WidgetChoiceOption>().Single(option => option.Title == title);

    private static WidgetToggleOption Toggle(IReadOnlyList<WidgetOption> options, string title) =>
        options.OfType<WidgetToggleOption>().Single(option => option.Title == title);

    private (DockerSettingsPage Page, DockerSettingsSource Source) Page(DockerWidgetSettings? stored = null, IWslDistributionCatalog? catalog = null)
    {
        var store = new InMemoryWidgetSettingsStore();
        if (stored is not null)
        {
            store.Save(Meerkat.Widgets.Docker.DockerWidget.WidgetId, stored);
        }

        var source = new DockerSettingsSource(store, _registry);
        return (new DockerSettingsPage(source, catalog ?? new FakeDistributionCatalog(), _registry, shells: null, new FakeSshClient()), source);
    }

    [Fact]
    public void AMachine_IsShownReadOnlyUntilTheUserDecidesOtherwise()
    {
        var page = new DockerSettingsPageViewModel(new DockerWidgetSettings(), [Build, Prod]);
        var changes = 0;
        page.Changed += (_, _) => changes++;

        page.AddMachineCommand.Execute(Build);
        var build = Assert.Single(page.Machines);
        Assert.Equal(("build", "ci@build.example.org", "read-only"), (build.Name, build.Destination, build.AccessText));
        Assert.False(build.CanCheck);

        build.AllowActions = true;
        build.ScanImages = true;
        Assert.Equal("start/stop allowed · scanned", build.AccessText);
        var use = Assert.Single(page.ToSettings().Machines);
        Assert.Equal((Build.Id, true, true, true), (use.MachineId, use.ShowContainers, use.AllowActions, use.ScanImages));
        Assert.Equal(3, changes);

        // Adding it again, however the request came about, changes nothing.
        page.AddMachineCommand.Execute(Build);
        Assert.Single(page.Machines);
        Assert.Equal(3, changes);

        build.ToggleOpenCommand.Execute(null);
        Assert.False(build.IsOpen);
        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task AMachineWithoutACheck_SaysNothingWhenAsked()
    {
        var page = new DockerSettingsPageViewModel(new DockerWidgetSettings(), [Build]);
        page.AddMachineCommand.Execute(Build);

        await page.Machines[0].CheckCommand.ExecuteAsync(null);

        Assert.Equal((string.Empty, false), (page.Machines[0].CheckResult, page.Machines[0].IsCheckFailed));
    }

    [Fact]
    public async Task AMachineWhoseUserMayNotUseDocker_IsReportedWhereItWasAdded()
    {
        var page = new DockerSettingsPageViewModel(
            new DockerWidgetSettings(),
            [Build],
            checkDocker: _ => Task.FromException<string>(new ContainerProviderException(
                ContainerFailureKind.PermissionDenied, "ssh build docker version", 1, "permission denied while trying to connect to the Docker daemon socket")));
        page.AddMachineCommand.Execute(Build);
        var build = page.Machines[0];
        Assert.True(build.CanCheck);

        await build.CheckCommand.ExecuteAsync(null);

        // Said here, with what to do about it, and not only once the Docker page stays empty.
        Assert.True(build.IsCheckFailed);
        Assert.StartsWith("Not allowed to use Docker. The user Meerkat signs in with on \"build\"", build.CheckResult);
        Assert.Contains("docker group", build.CheckResult);
    }

    [Fact]
    public async Task AMachineWhosePasswordIsMissing_SaysSoInsteadOfAnUnexpectedError()
    {
        // Signed in to with a password that was never stored, as after moving the settings file to another computer.
        var machine = new SshMachine { Name = "build", Address = "build.example.org", User = "deploy", Authentication = SshAuthentication.Password };
        var registry = new MachineRegistry(new InMemoryWidgetSettingsStore(), new Git.InMemorySecretStore());
        var page = new DockerSettingsPageViewModel(
            new DockerWidgetSettings(),
            [machine],
            checkDocker: checkedMachine => new SshContainerProvider(new OpenSshClient(), () => registry.GetTarget(checkedMachine)).CheckAsync(CancellationToken.None));
        page.AddMachineCommand.Execute(machine);

        // Refused before anything is started: without a password there is nothing to connect with.
        await page.Machines[0].CheckCommand.ExecuteAsync(null);

        Assert.True(page.Machines[0].IsCheckFailed);
        Assert.Equal("No password is stored for this host. Enter it in the settings.", page.Machines[0].CheckResult);
    }

    [Fact]
    public async Task AnAddressThatIsNoHostName_IsNamedAsTheReason()
    {
        // Only possible by editing the settings file; the Machines page does not take such an address.
        var machine = new SshMachine { Name = "build", Address = "build example" };
        var registry = new MachineRegistry(new InMemoryWidgetSettingsStore(), new Git.InMemorySecretStore());
        var page = new DockerSettingsPageViewModel(
            new DockerWidgetSettings(),
            [machine],
            checkDocker: checkedMachine => new SshContainerProvider(new OpenSshClient(), () => registry.GetTarget(checkedMachine)).CheckAsync(CancellationToken.None));
        page.AddMachineCommand.Execute(machine);

        await page.Machines[0].CheckCommand.ExecuteAsync(null);

        Assert.True(page.Machines[0].IsCheckFailed);
        Assert.Equal("'build example' is not a valid host name.", page.Machines[0].CheckResult);
    }

    [Fact]
    public void AMachineWithoutAName_GoesByItsAddressWithoutTheSpacesAroundIt()
    {
        // Spaces only get there by editing the settings file; the connection ignores them, and so does the name.
        var unnamed = new SshMachine { Name = "  ", Address = " build.example.org " };
        var named = new SshMachine { Name = " Build server ", Address = "build.example.org" };
        var page = new DockerSettingsPageViewModel(new DockerWidgetSettings(), [unnamed, named]);
        page.AddMachineCommand.Execute(unnamed);

        Assert.Equal(("build.example.org", "Build server"), (unnamed.DisplayName, named.DisplayName));
        Assert.Equal(("build.example.org", "build.example.org"), (page.Machines[0].Name, page.Machines[0].Destination));
        Assert.Equal("build.example.org", DockerHost.From(unnamed, new DockerMachineUse { MachineId = unnamed.Id }, 20).DisplayName);
    }

    [Fact]
    public void TheListOfIgnoredVulnerabilities_FoldsAndCountsWhatIsInIt()
    {
        var settings = new DockerWidgetSettings();
        settings.Security.Ignored.Add(new IgnoredVulnerability { Id = "CVE-2026-0001", Package = "openssl" });
        var page = new DockerSettingsPageViewModel(settings);
        Assert.True(page.HasIgnored);

        page.ToggleIgnoredListCommand.Execute(null);
        Assert.True(page.IsIgnoredListOpen);

        page.RestoreIgnoredCommand.Execute(page.Ignored[0]);
        Assert.False(page.HasIgnored);
        Assert.Equal("Ignored vulnerabilities (0)", page.IgnoredLinkText);
        Assert.Empty(page.ToSettings().Security.Ignored);
    }

    // ---- The scanner of a system ----

    [Fact]
    public async Task ASystemThatCannotBeAsked_HasAnUnknownScanner()
    {
        var scanner = new FakeImageScanner { DetectFailure = new DockerShellException("The machine did not answer.") };
        var status = new ScannerStatusViewModel(scanner);

        await status.DetectAsync();

        // Whether the system can be reached is the business of the Docker page; installing is not offered blindly.
        Assert.Equal(("scanner unknown", "The machine did not answer.", false), (status.Text, status.Error, status.CanInstall));

        status.Clear();
        Assert.Equal((string.Empty, null, false), (status.Text, status.Error, status.CanInstall));
    }

    [Fact]
    public async Task AnInstallationThatFails_SaysWhatTheSystemAnsweredAndCanBeRepeated()
    {
        var status = new ScannerStatusViewModel(new FailingInstaller());
        await status.DetectAsync();

        await status.InstallCommand.ExecuteAsync(null);

        Assert.Equal("no scanner", status.Text);
        Assert.Equal("Trivy could not be installed. curl: (6) Could not resolve host", status.Error);
        Assert.True(status.CanInstall);
    }

    [Fact]
    public async Task WhereSystemsCannotBeAsked_NoScannerIsLookedFor()
    {
        var status = new ScannerStatusViewModel(scanner: null);

        await status.DetectAsync();
        await status.InstallCommand.ExecuteAsync(null);

        Assert.Equal((string.Empty, false), (status.Text, status.CanInstall));
    }

    // ---- The file of earlier scans ----

    [Fact]
    public void ScanResults_AreKeptPerDockerSystemAcrossRestarts()
    {
        var path = Path.Combine(_directory, "nested", "scans.json");
        var scannedAt = new DateTimeOffset(2026, 11, 27, 15, 42, 0, TimeSpan.Zero);
        var store = new FileScanStore(path);
        Assert.Empty(store.Load("local").Images);

        store.Save("local", new StoredScans
        {
            LastFullScan = scannedAt,
            Images = { ["sha256:aaa"] = new StoredImageScan { ScannedAt = scannedAt } },
            FirstSeen = { ["CVE-2026-0001"] = scannedAt },
        });
        store.Save("build", new StoredScans());

        var restarted = new FileScanStore(path);
        var local = restarted.Load("local");
        Assert.Equal(scannedAt, local.LastFullScan);
        Assert.Equal(scannedAt, local.Images["sha256:aaa"].ScannedAt);
        Assert.Equal(scannedAt, local.FirstSeen["CVE-2026-0001"]);
        Assert.Null(restarted.Load("build").LastFullScan);
        Assert.Empty(restarted.Load("never seen").Images);
    }

    [Fact]
    public void AScanFileThatCannotBeRead_IsAsGoodAsNone()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "scans.json");
        File.WriteAllText(path, "{ \"local\": ");
        var store = new FileScanStore(path);

        // Everything in the file can be found out again by scanning.
        Assert.Empty(store.Load("local").Images);

        store.Save("local", new StoredScans { LastFullScan = DateTimeOffset.UnixEpoch });
        Assert.Equal(DateTimeOffset.UnixEpoch, new FileScanStore(path).Load("local").LastFullScan);
    }

    [Fact]
    public void ScanResultsThatCannotBeWritten_StayInMemory()
    {
        // The folder the file belongs into is a file itself.
        Directory.CreateDirectory(_directory);
        var blocked = Path.Combine(_directory, "blocked");
        File.WriteAllText(blocked, "not a folder");
        var store = new FileScanStore(Path.Combine(blocked, "scans.json"));

        store.Save("local", new StoredScans { LastFullScan = DateTimeOffset.UnixEpoch });

        // Losing them only costs another scan after a restart; the running widget goes on with what it has.
        Assert.Equal(DateTimeOffset.UnixEpoch, store.Load("local").LastFullScan);
    }

    private sealed class FakeDistributionCatalog(params string[] names) : IWslDistributionCatalog
    {
        public Exception? Failure { get; init; }

        public Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken) =>
            Failure is null ? Task.FromResult<IReadOnlyList<string>>(names) : Task.FromException<IReadOnlyList<string>>(Failure);
    }

    private sealed class FailingInstaller : IImageScanner
    {
        public Task<ScannerInfo?> DetectAsync(CancellationToken cancellationToken) => Task.FromResult<ScannerInfo?>(null);

        public Task<IReadOnlyList<Vulnerability>> ScanAsync(string imageId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Vulnerability>>([]);

        public Task UpdateDatabaseAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<ScannerInfo> InstallAsync(CancellationToken cancellationToken) =>
            Task.FromException<ScannerInfo>(new ScannerException("Trivy could not be installed.", "curl: (6) Could not resolve host"));
    }
}

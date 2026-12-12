using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using Meerkat.App.Diagnostics;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.Tests.Git;

namespace Meerkat.Tests.App;

public sealed class PluginUpdateServiceTests : IDisposable
{
    private const string Sample = "Meerkat.Plugins.Sample";
    private static readonly Uri Team = new("https://git.acme.example/plugins/PluginList.xml");

    private readonly TemporaryDirectory _root = new();
    private readonly Lists _lists = new();
    private readonly PluginListTests.FakeStore _store = new();
    private readonly SettingsService _settings;

    public PluginUpdateServiceTests()
    {
        _settings = new SettingsService(Path.Combine(_root.Path, "settings.json"));
        _settings.Current.KeepPluginsUpToDate = true;
    }

    public void Dispose() => _root.Dispose();

    private string Plugins => Path.Combine(_root.Path, "plugins");

    private string Waiting => Path.Combine(_root.Path, "plugins-waiting");

    private string Log => Path.Combine(_root.Path, "errors.log");

    [Fact]
    public async Task WithTheSwitchOff_NoListIsAsked()
    {
        _settings.Current.KeepPluginsUpToDate = false;
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, zip));
        var downloads = new Downloads(zip);

        await Service(downloads).CheckAsync(CancellationToken.None);

        Assert.Empty(_lists.Asked);
        Assert.Empty(downloads.Asked);
    }

    [Fact]
    public async Task ALaterVersionThatCanDoNoMore_IsFetched_AndMovesInAtTheNextStart()
    {
        await InstallAsync(Sample, SampleZip(), PluginList.Address);
        var later = SampleZip(("Added.txt", "what the later version brings"));
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, later));
        var downloads = new Downloads(later);
        var installer = Installer(downloads);

        await Service(downloads).CheckAsync(CancellationToken.None);

        Assert.Equal([Sample], installer.Staged());

        // What was read is kept, so the page of the plugins shows it without asking again.
        Assert.Equal(_lists.Texts[PluginList.Address], _store.Text);

        // Nothing is replaced while Meerkat runs.
        Assert.False(File.Exists(Path.Combine(Plugins, Sample, "Added.txt")));
        PluginChanges.Apply(_settings, Plugins, stagingDirectory: Waiting);

        Assert.True(File.Exists(Path.Combine(Plugins, Sample, "Added.txt")));
        Assert.Equal(PluginList.Address, installer.InstalledFrom(Sample));
    }

    [Fact]
    public async Task ALaterVersionThatCanDoMore_WaitsForTheUser()
    {
        // Of the version that is installed nothing can be read, so everything the later one can do is new.
        await InstallAsync(Sample, Zip((Sample + ".dll", "no assembly")), PluginList.Address);
        var later = SampleZip();
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, later));
        var entry = Assert.Single(PluginList.Parse(_lists.Texts[PluginList.Address]));
        var downloads = new Downloads(later);
        var service = Service(downloads);
        Assert.False(service.IsHeld(entry));

        await service.CheckAsync(CancellationToken.None);

        Assert.Empty(Installer(downloads).Staged());
        Assert.True(service.IsHeld(entry));

        // It is not fetched a second time while the list offers the same.
        await service.CheckAsync(CancellationToken.None);

        Assert.Single(downloads.Asked);
    }

    [Fact]
    public async Task APluginThatWasCopiedIntoTheFolderByHand_IsLeftAlone_AndNoListIsAskedForIt()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, list: null);
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, zip));
        var downloads = new Downloads(zip);

        await Service(downloads).CheckAsync(CancellationToken.None);

        Assert.Empty(_lists.Asked);
        Assert.Empty(downloads.Asked);
    }

    [Fact]
    public async Task AListThatWasAdded_TakesPartOnlyWhereThatIsSwitchedOn()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, Team);
        _settings.Current.PluginLists = [Team.AbsoluteUri];
        _lists.Texts[Team] = PluginListTests.List(Listed(Sample, zip));
        var downloads = new Downloads(zip);
        var service = Service(downloads);

        await service.CheckAsync(CancellationToken.None);

        Assert.Empty(_lists.Asked);

        _settings.Current.PluginListsKeptUpToDate = [Team.AbsoluteUri];
        await service.CheckAsync(CancellationToken.None);

        Assert.Equal([Team], _lists.Asked.Select(asked => asked.Address));
        Assert.Equal([Sample], Installer(downloads).Staged());
    }

    [Fact]
    public async Task AListThatIsSwitchedOff_IsNotAsked()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        await InstallAsync("Acme.Deploys", Zip(("Acme.Deploys.dll", "assembly")), Team);
        _settings.Current.UsePublicPluginList = false;
        _settings.Current.PluginLists = [Team.AbsoluteUri];
        _settings.Current.PluginListsOff = [Team.AbsoluteUri];
        _settings.Current.PluginListsKeptUpToDate = [Team.AbsoluteUri];

        await Service(new Downloads(zip)).CheckAsync(CancellationToken.None);

        Assert.Empty(_lists.Asked);
    }

    [Fact]
    public async Task APlugin_IsOnlyUpdatedFromTheListItWasInstalledFrom()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, Team);
        await InstallAsync("Acme.Deploys", Zip(("Acme.Deploys.dll", "assembly")), PluginList.Address);
        _settings.Current.PluginLists = [Team.AbsoluteUri];

        // The list of Meerkat names a plugin of the same Id in a later version; the one that is installed is of the team.
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, zip));
        var downloads = new Downloads(zip);

        await Service(downloads).CheckAsync(CancellationToken.None);

        Assert.Equal([PluginList.Address], _lists.Asked.Select(asked => asked.Address));
        Assert.Empty(downloads.Asked);
    }

    [Fact]
    public async Task AListThatSignsIn_IsReadWithTheTokenOfItsAccount()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, Team);
        _settings.Current.PluginLists = [Team.AbsoluteUri];
        _settings.Current.PluginListsKeptUpToDate = [Team.AbsoluteUri];
        _lists.Texts[Team] = PluginListTests.List(Listed(Sample, zip));
        var tokens = new PluginListTokens(new InMemorySecretStore());
        tokens.Keep(Team, "glpat-read-only");

        await Service(new Downloads(zip), tokens: tokens).CheckAsync(CancellationToken.None);

        Assert.Equal((Team, "glpat-read-only"), Assert.Single(_lists.Asked));
    }

    [Theory]
    [InlineData("1.4.0", "windows", 2, true)]
    [InlineData("2.0.0", "windows", 2, true)]
    [InlineData("1.0.0", "macos", 2, true)]
    [InlineData("1.0.0", "windows", 3, true)]
    [InlineData("1.0.0", "windows", 2, false)]
    public async Task WhatIsNoLaterVersionThatFitsAndCanBeFetched_IsNotFetched(string installed, string platform, int contracts, bool download)
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        _lists.Texts[PluginList.Address] = PluginListTests.List(download ? Listed(Sample, zip) : PluginListTests.Entry(Sample));
        var downloads = new Downloads(zip);

        await Service(downloads, installed, platform, contracts).CheckAsync(CancellationToken.None);

        Assert.Single(_lists.Asked);
        Assert.Empty(downloads.Asked);
    }

    [Fact]
    public async Task APluginThatWaitsToBeRemoved_IsNotFetched()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, zip));
        _settings.Current.PluginsToRemove.Add(Sample.ToUpperInvariant());
        var downloads = new Downloads(zip);

        await Service(downloads).CheckAsync(CancellationToken.None);

        Assert.Empty(_lists.Asked);
        Assert.Empty(downloads.Asked);
    }

    [Fact]
    public async Task AnUpdateThatWaitsForTheRestart_IsNotFetchedAgain()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, zip));
        var downloads = new Downloads(zip);
        var service = Service(downloads);

        await service.CheckAsync(CancellationToken.None);
        await service.CheckAsync(CancellationToken.None);

        Assert.Single(downloads.Asked);
        Assert.Equal([Sample], Installer(downloads).Staged());
    }

    [Fact]
    public async Task AListThatCannotBeRead_ChangesNothing_AndIsWrittenToTheLog()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        _lists.Failure = new HttpRequestException("No such host is known.");
        var downloads = new Downloads(zip);

        await Service(downloads).CheckAsync(CancellationToken.None);

        Assert.Empty(downloads.Asked);
        Assert.Equal(0, _store.Saved);
        Assert.Contains("No such host is known.", File.ReadAllText(Log), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADownloadThatIsNotWhatTheListNames_IsNotInstalled_AndIsTriedAgainTheNextTime()
    {
        var named = SampleZip();
        await InstallAsync(Sample, named, PluginList.Address);
        _lists.Texts[PluginList.Address] = PluginListTests.List(Listed(Sample, named));
        var downloads = new Downloads(SampleZip(("Added.txt", "what the address serves today")));
        var service = Service(downloads);

        await service.CheckAsync(CancellationToken.None);

        Assert.Empty(Installer(downloads).Staged());
        var log = File.ReadAllText(Log);
        Assert.Contains(Sample, log, StringComparison.Ordinal);
        Assert.Contains("SHA-256", log, StringComparison.Ordinal);

        await service.CheckAsync(CancellationToken.None);

        Assert.Equal(2, downloads.Asked.Count);
    }

    [Fact]
    public async Task TheLists_AreAskedShortlyAfterTheStart_AndThenOnceADay()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        _lists.Texts[PluginList.Address] = PluginListTests.List(PluginListTests.Entry(Sample));
        var waits = new List<TimeSpan>();

        // The third wait is the one Meerkat ends in.
        Task Wait(TimeSpan time, CancellationToken cancellationToken)
        {
            waits.Add(time);
            return waits.Count < 3 ? Task.CompletedTask : Task.FromCanceled(new CancellationToken(canceled: true));
        }

        await Service(new Downloads(zip), wait: Wait).RunAsync(CancellationToken.None);

        Assert.Equal([TimeSpan.FromSeconds(10), TimeSpan.FromHours(24), TimeSpan.FromHours(24)], waits);
        Assert.Equal(2, _lists.Asked.Count);
    }

    [Fact]
    public async Task ACheckThatFailsInAWayNobodyForesaw_IsWrittenToTheLog_AndTheNextOneStillRuns()
    {
        var zip = SampleZip();
        await InstallAsync(Sample, zip, PluginList.Address);
        _lists.Failure = new InvalidOperationException("Something nobody foresaw.");
        var waits = 0;
        Task Wait(TimeSpan time, CancellationToken cancellationToken) =>
            ++waits < 3 ? Task.CompletedTask : Task.FromCanceled(new CancellationToken(canceled: true));

        await Service(new Downloads(zip), wait: Wait).RunAsync(CancellationToken.None);

        Assert.Equal(2, _lists.Asked.Count);
        Assert.Contains("Something nobody foresaw.", File.ReadAllText(Log), StringComparison.Ordinal);
    }

    private PluginInstaller Installer(IPluginDownloadSource downloads, PluginListTokens? tokens = null) =>
        new(downloads, Waiting, tokens, Plugins);

    private PluginUpdateService Service(
        Downloads downloads,
        string installed = "1.0.0",
        string platform = "windows",
        int contracts = 2,
        PluginListTokens? tokens = null,
        Func<TimeSpan, CancellationToken, Task>? wait = null) =>
        new(
            _lists,
            _store,
            Installer(downloads, tokens),
            _settings,
            () => Directory.EnumerateDirectories(Plugins).Select(directory => (Path.GetFileName(directory), (string?)installed)),
            platform,
            contracts,
            tokens,
            new ErrorLog(Log),
            wait);

    // Puts a plugin in place as Meerkat does when it starts: from a list, or with no list as one that was copied there.
    private async Task InstallAsync(string id, byte[] zip, Uri? list)
    {
        var installer = Installer(new Downloads(zip));
        await installer.StageAsync(Entry(id, zip), list, CancellationToken.None);
        PluginChanges.Apply(_settings, Plugins, stagingDirectory: Waiting);
    }

    private static PluginDescription Entry(string id, byte[] zip) =>
        new(id, "Deploys", "Acme", "Says which version runs where.", new Uri("https://example.org/acme/deploys"), ["windows", "linux"], 2)
        {
            Version = "1.0.0",
            Download = new PluginDownload(new Uri($"https://example.org/{id}.zip"), Convert.ToHexStringLower(SHA256.HashData(zip))),
        };

    private static string Listed(string id, byte[] zip) =>
        PluginListTests.Entry(id).Replace(
            "</Plugin>",
            $"<Version>1.4.0</Version><Download><Url>https://example.org/{id}.zip</Url><Sha256>{Convert.ToHexStringLower(SHA256.HashData(zip))}</Sha256></Download></Plugin>",
            StringComparison.Ordinal);

    // The sample plugin as a download: real code, so that what it can do is read from it.
    private static byte[] SampleZip(params (string Name, string Content)[] more)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "plugins", Sample);
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in Directory.GetFiles(folder, "*.dll"))
            {
                using var entry = archive.CreateEntry(Path.GetFileName(file)).Open();
                entry.Write(File.ReadAllBytes(file));
            }

            foreach (var (name, content) in more)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static byte[] Zip(params (string Name, string Content)[] files)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private sealed class Lists : IPluginListSource
    {
        public Dictionary<Uri, string> Texts { get; } = [];

        public Exception? Failure { get; set; }

        public List<(Uri Address, string? Token)> Asked { get; } = [];

        public Task<string> ReadAsync(Uri address, string? token, CancellationToken cancellationToken)
        {
            Asked.Add((address, token));
            return Failure is not null
                ? Task.FromException<string>(Failure)
                : Texts.TryGetValue(address, out var text)
                    ? Task.FromResult(text)
                    : Task.FromException<string>(new HttpRequestException("Nobody answers there."));
        }
    }

    private sealed class Downloads(byte[] content) : IPluginDownloadSource
    {
        public List<Uri> Asked { get; } = [];

        public Task<byte[]> ReadAsync(Uri url, string? token, CancellationToken cancellationToken)
        {
            Asked.Add(url);
            return Task.FromResult(content);
        }
    }
}

using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;

namespace Meerkat.Tests.App;

public sealed class PluginInstallerTests : IDisposable
{
    private readonly TemporaryDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private string Plugins => Path.Combine(_root.Path, "plugins");

    private string Waiting => Path.Combine(_root.Path, "plugins-waiting");

    [Fact]
    public async Task APlugin_IsFetchedChecked_AndWaitsForTheNextStart()
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"), ("Acme.Deploys.xml", "description"), ("lib/Helper.dll", "library"));
        var source = new Downloads(zip);
        var installer = new PluginInstaller(source, Waiting);
        Assert.Empty(installer.Staged());

        await installer.StageAsync(Entry("Acme.Deploys", zip), CancellationToken.None);

        Assert.Equal(new Uri("https://example.org/Acme.Deploys.zip"), Assert.Single(source.Asked));
        Assert.Equal(["Acme.Deploys"], installer.Staged());
        Assert.Equal("library", File.ReadAllText(Path.Combine(Waiting, "Acme.Deploys", "lib", "Helper.dll")));

        // Nothing is in the plugins folder before Meerkat starts again.
        Assert.False(Directory.Exists(Path.Combine(Plugins, "Acme.Deploys")));

        PluginChanges.Apply(Settings(), Plugins, stagingDirectory: Waiting);

        Assert.Equal("assembly", File.ReadAllText(Path.Combine(Plugins, "Acme.Deploys", "Acme.Deploys.dll")));
        Assert.Equal("library", File.ReadAllText(Path.Combine(Plugins, "Acme.Deploys", "lib", "Helper.dll")));
        Assert.Empty(installer.Staged());
    }

    [Fact]
    public async Task ANewVersion_TakesThePlaceOfTheOneThatIsThere()
    {
        var old = Directory.CreateDirectory(Path.Combine(Plugins, "Acme.Deploys")).FullName;
        File.WriteAllText(Path.Combine(old, "Acme.Deploys.dll"), "old");
        File.WriteAllText(Path.Combine(old, "Gone.dll"), "a library the new version no longer brings");
        var zip = Zip(("Acme.Deploys.dll", "new"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);

        await installer.StageAsync(Entry("Acme.Deploys", zip), CancellationToken.None);
        Assert.Equal("old", File.ReadAllText(Path.Combine(old, "Acme.Deploys.dll")));

        PluginChanges.Apply(Settings(), Plugins, stagingDirectory: Waiting);

        Assert.Equal("new", File.ReadAllText(Path.Combine(old, "Acme.Deploys.dll")));
        Assert.False(File.Exists(Path.Combine(old, "Gone.dll")));
    }

    [Fact]
    public async Task WhatIsNotTheFileTheListNames_IsNotInstalled()
    {
        var named = Zip(("Acme.Deploys.dll", "what the entry was merged with"));
        var served = Zip(("Acme.Deploys.dll", "what the address serves today"));
        var installer = new PluginInstaller(new Downloads(served), Waiting);

        var failure = await Assert.ThrowsAsync<PluginInstallException>(() => installer.StageAsync(Entry("Acme.Deploys", named), CancellationToken.None));

        Assert.Contains("SHA-256", failure.Message, StringComparison.Ordinal);
        Assert.Empty(installer.Staged());
        Assert.False(Directory.Exists(Waiting) && Directory.EnumerateFileSystemEntries(Waiting).Any());
    }

    [Theory]
    [InlineData("../Acme.Deploys.dll")]
    [InlineData("lib/../../outside.dll")]
    public async Task AZipThatNamesAFileOutsideItsFolder_IsNotUnpacked(string name)
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"), (name, "elsewhere"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);

        var failure = await Assert.ThrowsAsync<PluginInstallException>(() => installer.StageAsync(Entry("Acme.Deploys", zip), CancellationToken.None));

        Assert.Contains("outside the folder", failure.Message, StringComparison.Ordinal);
        Assert.Empty(installer.Staged());
        Assert.Empty(Directory.EnumerateFileSystemEntries(Waiting));
        Assert.Equal(["plugins-waiting"], Directory.EnumerateFileSystemEntries(_root.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task AZipWithoutTheAssemblyOfThePlugin_IsNoPlugin()
    {
        // The files lie in a folder of the zip, or it is the zip of something else.
        var zip = Zip(("Acme.Deploys/Acme.Deploys.dll", "assembly"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);

        var failure = await Assert.ThrowsAsync<PluginInstallException>(() => installer.StageAsync(Entry("Acme.Deploys", zip), CancellationToken.None));

        Assert.Contains("holds no Acme.Deploys.dll at its top", failure.Message, StringComparison.Ordinal);
        Assert.Empty(installer.Staged());
    }

    [Fact]
    public async Task WhatIsNoZip_AndWhatCannotBeFetched_AreSaidSo()
    {
        var bytes = "<html>Not found</html>"u8.ToArray();
        var notAZip = await Assert.ThrowsAsync<PluginInstallException>(
            () => new PluginInstaller(new Downloads(bytes), Waiting).StageAsync(Entry("Acme.Deploys", bytes), CancellationToken.None));
        Assert.StartsWith("What was fetched could not be unpacked", notAZip.Message, StringComparison.Ordinal);

        var offline = await Assert.ThrowsAsync<PluginInstallException>(
            () => new PluginInstaller(new Downloads(null), Waiting).StageAsync(Entry("Acme.Deploys", bytes), CancellationToken.None));
        Assert.Equal("It could not be fetched from example.org: No such host is known.", offline.Message);

        // An entry that names nothing to fetch, or a name that is no folder.
        var nothing = new PluginInstaller(new Downloads(bytes), Waiting);
        await Assert.ThrowsAsync<PluginInstallException>(() => nothing.StageAsync(Entry("Acme.Deploys", bytes) with { Download = null }, CancellationToken.None));
        await Assert.ThrowsAsync<PluginInstallException>(() => nothing.StageAsync(Entry("..", bytes), CancellationToken.None));
    }

    [Fact]
    public async Task WhatWaits_CanBeTakenBack_AndWhatWasNotFinishedIsCleared()
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);
        await installer.StageAsync(Entry("Acme.Deploys", zip), CancellationToken.None);

        installer.Discard("Acme.Deploys");
        installer.Discard("..");

        Assert.Empty(installer.Staged());
        Assert.True(Directory.Exists(_root.Path));

        // Left behind by an installation that was cut short, and a folder that is no plugin.
        Directory.CreateDirectory(Path.Combine(Waiting, ".unfinished-1234"));
        Directory.CreateDirectory(Path.Combine(Waiting, "Not.A.Plugin"));

        PluginChanges.Apply(Settings(), Plugins, stagingDirectory: Waiting);

        Assert.Empty(Directory.EnumerateFileSystemEntries(Waiting));
        Assert.False(Directory.Exists(Path.Combine(Plugins, "Not.A.Plugin")));
    }

    [Fact]
    public async Task TheWebSource_FetchesOverHttpsOnly()
    {
        using var source = new WebPluginDownloadSource(new Answers("zip"u8.ToArray()));

        Assert.Equal("zip"u8.ToArray(), await source.ReadAsync(new Uri("https://example.org/Acme.Deploys.zip"), CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => source.ReadAsync(new Uri("http://example.org/Acme.Deploys.zip"), CancellationToken.None));
    }

    [Fact]
    public async Task ACard_AsksBeforeItInstalls_AndSaysWhatWaits()
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);
        var card = new ListedPluginViewModel(Entry("Acme.Deploys", zip), isInstalled: false, "windows", 2, _ => { }, installer: installer);
        Assert.True(card.CanInstall);
        Assert.Equal("Install", card.InstallText);
        Assert.Equal("1.4.0", card.Version);

        card.InstallCommand.Execute(null);

        Assert.True(card.IsConfirming);
        Assert.False(card.CanInstall);
        Assert.StartsWith("Install Deploys 1.4.0 from example.org?", card.Question, StringComparison.Ordinal);
        Assert.Empty(installer.Staged());

        card.CancelInstallCommand.Execute(null);
        Assert.True(card.CanInstall);

        card.InstallCommand.Execute(null);
        await card.ConfirmInstallCommand.ExecuteAsync(null);

        Assert.True(card.IsStaged);
        Assert.Null(card.Error);
        Assert.False(card.CanInstall);
        Assert.Equal("Is installed when Meerkat restarts.", card.Waiting);
        Assert.Equal(["Acme.Deploys"], installer.Staged());

        card.DiscardCommand.Execute(null);

        Assert.False(card.IsStaged);
        Assert.True(card.CanInstall);
        Assert.Empty(installer.Staged());
    }

    [Fact]
    public async Task ACard_SaysWhyAPluginWasNotInstalled()
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"));
        var card = new ListedPluginViewModel(
            Entry("Acme.Deploys", zip), isInstalled: false, "windows", 2, _ => { }, installer: new PluginInstaller(new Downloads(Zip(("Other.dll", "x"))), Waiting));

        card.InstallCommand.Execute(null);
        await card.ConfirmInstallCommand.ExecuteAsync(null);

        Assert.False(card.IsStaged);
        Assert.Contains("SHA-256", card.Error, StringComparison.Ordinal);
        Assert.True(card.CanInstall);

        // Asking again clears what went wrong.
        card.InstallCommand.Execute(null);
        Assert.Null(card.Error);
    }

    [Theory]
    // Not installed: offered.
    [InlineData(false, null, true, "Install")]
    // Installed in the version that is offered, or in a later one: nothing to do.
    [InlineData(true, "1.4.0", false, "Install")]
    [InlineData(true, "2.0.0", false, "Install")]
    // Installed in an earlier one.
    [InlineData(true, "1.3.9", true, "Update")]
    [InlineData(true, "1.3.9-preview.1", true, "Update")]
    // Installed, and nobody knows in which version.
    [InlineData(true, null, false, "Install")]
    public void WhatIsOffered_DependsOnWhatIsInstalled(bool isInstalled, string? installedVersion, bool offered, string text)
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"));

        var card = new ListedPluginViewModel(
            Entry("Acme.Deploys", zip), isInstalled, "windows", 2, _ => { }, installedVersion, new PluginInstaller(new Downloads(zip), Waiting));

        Assert.Equal(offered, card.CanInstall);
        Assert.Equal(text, card.InstallText);
    }

    [Fact]
    public void NothingIsOffered_ForWhatDoesNotFit_NamesNothingToFetch_OrWhereNothingIsInstalled()
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);
        var entry = Entry("Acme.Deploys", zip);

        Assert.False(new ListedPluginViewModel(entry, false, "freebsd", 2, _ => { }, installer: installer).CanInstall);
        Assert.False(new ListedPluginViewModel(entry, false, "windows", 3, _ => { }, installer: installer).CanInstall);
        Assert.False(new ListedPluginViewModel(entry with { Download = null }, false, "windows", 2, _ => { }, installer: installer).CanInstall);
        Assert.False(new ListedPluginViewModel(entry, false, "windows", 2, _ => { }).CanInstall);
    }

    [Fact]
    public void OnMacOS_WhatWasBuiltForLinux_CanBeInstalled_AndSaysThatNobodyTriedIt()
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);
        var entry = Entry("Acme.Deploys", zip);

        var forLinux = new ListedPluginViewModel(entry with { Platforms = ["linux"] }, false, "macos", 2, _ => { }, installer: installer);
        Assert.True(forLinux.CanInstall);
        Assert.Contains("not tried on macOS", forLinux.Note, StringComparison.Ordinal);

        // What its author ran on a Mac needs no word; what is for Windows alone stays out.
        var forMac = new ListedPluginViewModel(entry with { Platforms = ["linux", "macos"] }, false, "macos", 2, _ => { }, installer: installer);
        Assert.True(forMac.CanInstall);
        Assert.Null(forMac.Note);

        var forWindows = new ListedPluginViewModel(entry with { Platforms = ["windows"] }, false, "macos", 2, _ => { }, installer: installer);
        Assert.False(forWindows.CanInstall);
        Assert.Equal("Runs on Windows only.", forWindows.Note);

        // Linux takes nothing that was not built for it, as before.
        Assert.False(new ListedPluginViewModel(entry with { Platforms = ["windows"] }, false, "linux", 2, _ => { }, installer: installer).CanInstall);
    }

    [Fact]
    public async Task TheList_KnowsWhatWaits_AlsoWhenTheSettingsOpenAgain()
    {
        var zip = Zip(("Acme.Deploys.dll", "assembly"));
        var installer = new PluginInstaller(new Downloads(zip), Waiting);
        var list = new PluginListTests.FakeSource { Text = PluginListTests.List(Listed("Acme.Deploys", zip)) };
        var registry = new PluginRegistryViewModel(list, [], "windows", 2, _ => { }, installer: installer);
        await registry.LoadCommand.ExecuteAsync(null);
        Assert.False(registry.NeedsRestart);
        var changes = new List<string?>();
        registry.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        var card = Assert.Single(registry.Listed);
        card.InstallCommand.Execute(null);
        await card.ConfirmInstallCommand.ExecuteAsync(null);

        Assert.True(registry.NeedsRestart);
        Assert.Contains(nameof(PluginRegistryViewModel.NeedsRestart), changes);

        // The search does not make the card forget.
        registry.Query = "deploys";
        Assert.True(Assert.Single(registry.Listed).IsStaged);

        // The settings are closed and opened again before Meerkat restarts.
        var again = new PluginRegistryViewModel(list, [], "windows", 2, _ => { }, installer: installer);
        await again.LoadCommand.ExecuteAsync(null);

        Assert.True(again.NeedsRestart);
        Assert.True(Assert.Single(again.Listed).IsStaged);
    }

    private static string Listed(string id, byte[] zip) =>
        PluginListTests.Entry(id).Replace(
            "</Plugin>",
            $"<Version>1.4.0</Version><Download><Url>https://example.org/{id}.zip</Url><Sha256>{Convert.ToHexStringLower(SHA256.HashData(zip))}</Sha256></Download></Plugin>",
            StringComparison.Ordinal);

    private static PluginDescription Entry(string id, byte[] zip) =>
        new(id, "Deploys", "Acme", "Says which version runs where.", new Uri("https://example.org/acme/deploys"), ["windows", "linux"], 2)
        {
            Version = "1.4.0",
            Download = new PluginDownload(new Uri($"https://example.org/{(id == ".." ? "x" : id)}.zip"), Convert.ToHexStringLower(SHA256.HashData(zip))),
        };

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

    private SettingsService Settings() => new(Path.Combine(_root.Path, "settings.json"));

    private sealed class Downloads(byte[]? content) : IPluginDownloadSource
    {
        public List<Uri> Asked { get; } = [];

        public Task<byte[]> ReadAsync(Uri url, CancellationToken cancellationToken)
        {
            Asked.Add(url);
            return content is null
                ? Task.FromException<byte[]>(new HttpRequestException("No such host is known."))
                : Task.FromResult(content);
        }
    }

    private sealed class Answers(byte[] content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(content) });
    }
}

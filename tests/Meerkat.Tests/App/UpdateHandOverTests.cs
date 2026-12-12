using System.IO;
using Meerkat.App.Updates;
using Meerkat.Platform;

namespace Meerkat.Tests.App;

/// <summary>A system where Meerkat does not install a new version: it says there is one and hands the download over.</summary>
public sealed class UpdateHandOverTests : IDisposable
{
    private readonly UpdateTestContext _context = new(handsOver: true);

    public void Dispose() => _context.Dispose();

    private string Download => Path.Combine(_context.DownloadsDirectory, "Meerkat-1.1.0-win-x64.zip");

    [Fact]
    public async Task ANewVersion_IsDownloadedCheckedAndPutIntoTheFolderForDownloads()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");

        await _context.Service.CheckAsync(userInitiated: false);

        Assert.Equal(UpdateState.Ready, _context.Service.State);
        Assert.True(File.Exists(Download));
        Assert.Equal("Version 1.1.0 is downloaded", _context.ViewModel.Headline);
        Assert.Equal("Put the new one in place of the old one.", _context.ViewModel.StatusText);
        Assert.Equal("Meerkat 1.1.0 is downloaded", _context.ViewModel.CardTitle);
        Assert.Equal("Put the new one in place of the old one.", _context.ViewModel.CardSubtitle);
        Assert.Equal("Update 1.1.0 downloaded", _context.ViewModel.Notice);
        Assert.Equal("Show update 1.1.0", _context.ViewModel.TrayActionText);
        Assert.True(_context.ViewModel.IsCardVisible);
    }

    [Fact]
    public async Task TheButton_ShowsTheDownload_AndNothingIsInstalledOrRestarted()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);
        var restarts = 0;
        _context.Service.RestartRequested += (_, _) => restarts++;

        Assert.Equal("Show the download", _context.ViewModel.InstallActionText);
        _context.ViewModel.RestartAndInstallCommand.Execute(null);

        Assert.Equal([Download], _context.HandOver.Shown);
        Assert.Empty(_context.Installer.Installed);
        Assert.Equal(0, restarts);
        Assert.Equal(UpdateState.Ready, _context.Service.State);
        Assert.False(_context.ViewModel.IsCardVisible);
    }

    [Fact]
    public async Task InstallingWhenMeerkatExits_IsNotOffered_AndDoesNothing()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);

        Assert.False(_context.ViewModel.CanInstallOnExit);
        Assert.False(_context.ViewModel.InstallOnExitCommand.CanExecute(null));

        _context.Service.InstallOnExit = true;
        _context.Service.InstallPendingOnExit();

        Assert.Empty(_context.Installer.Installed);
        Assert.Empty(_context.HandOver.Shown);
    }

    [Fact]
    public async Task ADownloadThatDoesNotMatchItsChecksum_IsNotHandedOver()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        _context.Feed.PublishedHash = new string('0', 64);

        await _context.Service.CheckAsync(userInitiated: false);

        Assert.Equal(UpdateState.Failed, _context.Service.State);
        Assert.False(File.Exists(Download));
    }

    [Fact]
    public async Task ADownloadOfAnEarlierSession_IsTakenAgain_WhileItIsTheFileThatWasChecked()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);

        using var later = new UpdateTestContext(previousSession: _context, handsOver: true);
        later.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await later.Service.CheckAsync(userInitiated: false);

        Assert.Equal(UpdateState.Ready, later.Service.State);
        Assert.Equal(0, later.Feed.Downloads);
    }

    // The folder for downloads is the user's: what lies there may have been changed or removed since.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADownloadThatWasChangedOrRemoved_IsFetchedAgain(bool removed)
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);
        if (removed)
        {
            File.Delete(Download);
        }
        else
        {
            File.WriteAllText(Download, "something else");
        }

        using var later = new UpdateTestContext(previousSession: _context, handsOver: true);
        later.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await later.Service.CheckAsync(userInitiated: false);

        Assert.Equal(UpdateState.Ready, later.Service.State);
        Assert.Equal(1, later.Feed.Downloads);
    }

    [Fact]
    public async Task ADownloadThatCannotBeShown_StaysReady_AndSaysWhereItIs()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);
        _context.HandOver.ShowFailure = new InvalidOperationException("no file manager");

        _context.ViewModel.RestartAndInstallCommand.Execute(null);

        Assert.Equal(UpdateState.Ready, _context.Service.State);
        Assert.Contains(Download, _context.ViewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains("no file manager", _context.ViewModel.StatusText, StringComparison.Ordinal);
    }

    // A copy without a version was built from the source; no release is a newer one of it.
    [Fact]
    public async Task ACopyWithoutAVersion_IsNotLookedAfter()
    {
        using var fromSource = new UpdateTestContext(installedVersion: "0.0.0", handsOver: true);
        fromSource.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");

        await fromSource.Service.CheckAsync(userInitiated: true);

        Assert.Equal(UpdateState.Unsupported, fromSource.Service.State);
        Assert.False(fromSource.Service.HandsOver);
        Assert.Equal("Updates are unavailable in this build", fromSource.ViewModel.Headline);
    }

    [Fact]
    public void TheParser_TakesTheFileTheSystemNames()
    {
        const string Json = """
            [ { "tag_name": "v1.1.0", "draft": false, "prerelease": false, "body": "", "html_url": "https://github.com/dominique-boerner/meerkat/releases/tag/v1.1.0",
                "assets": [ { "name": "Meerkat-1.1.0-win-x64.zip", "size": 200, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/Meerkat-1.1.0-win-x64.zip" },
                            { "name": "Meerkat-1.1.0-osx-arm64.dmg", "size": 300, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/Meerkat-1.1.0-osx-arm64.dmg" },
                            { "name": "SHA256SUMS.txt", "size": 1, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/SHA256SUMS.txt" } ] } ]
            """;

        var release = GitHubReleaseParser.SelectLatest(Json, includePrerelease: false, selfContained: true, (version, _) => $"Meerkat-{version}-osx-arm64.dmg");
        var missing = GitHubReleaseParser.SelectLatest(Json, includePrerelease: false, selfContained: true, (version, _) => $"Meerkat-{version}-osx-x64.dmg");

        Assert.Equal("Meerkat-1.1.0-osx-arm64.dmg", release?.AssetName);
        Assert.Equal(300, release?.AssetSize);
        Assert.Null(missing);
    }

    [Fact]
    public void WhereMeerkatInstallsItself_NothingIsHandedOver()
    {
        var none = new NoUpdateHandOver();

        Assert.False(none.IsSupported);
        Assert.Throws<NotSupportedException>(() => none.Show("Meerkat.zip"));
        Assert.Throws<NotSupportedException>(() => none.AssetName(new SemanticVersion(1, 0, 0), selfContained: false));
    }
}

using System.Globalization;
using System.IO;
using Meerkat.App.Settings;
using Meerkat.App.Updates;

namespace Meerkat.Tests.App;

/// <summary>What the settings page, the card and the tray menu say about an update in each of its states.</summary>
public sealed class UpdateViewModelTests : IDisposable
{
    private readonly UpdateTestContext _context = new();

    private UpdateViewModel ViewModel => _context.ViewModel;

    public void Dispose() => _context.Dispose();

    [Fact]
    public void WithNothingToInstall_OnlyLookingForUpdatesIsOffered()
    {
        Assert.Equal("Meerkat is up to date", ViewModel.Headline);
        Assert.Equal("Installed: 1.0.0 · Channel: Stable", ViewModel.Subtitle);
        Assert.False(ViewModel.HasStatus);
        Assert.False(ViewModel.HasUpdate);
        Assert.Null(ViewModel.TrayActionText);
        Assert.False(ViewModel.IsInstallActionVisible);
        Assert.True(ViewModel.CheckNowCommand.CanExecute(null));
        Assert.False(ViewModel.DownloadCommand.CanExecute(null));
        Assert.False(ViewModel.RestartAndInstallCommand.CanExecute(null));
        Assert.False(ViewModel.InstallOnExitCommand.CanExecute(null));
        Assert.False(ViewModel.CancelDownloadCommand.CanExecute(null));

        // Nothing to run from the tray either; choosing the entry must not start anything.
        ViewModel.RunTrayAction();
        Assert.Equal(0, _context.Feed.Downloads);
        Assert.Empty(_context.Installer.Installed);
    }

    [Fact]
    public void TheChannel_IsNamedAsInTheSettings()
    {
        _context.Settings.Current.Updates.Channel = UpdateChannel.Prerelease;

        Assert.Equal("Installed: 1.0.0 · Channel: Pre-release", ViewModel.Subtitle);
    }

    [Fact]
    public async Task AnUpdateThatIsNotDownloadedYet_IsOfferedForDownload()
    {
        _context.Settings.Current.Updates.DownloadInBackground = false;
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        var refreshes = 0;
        ViewModel.PropertyChanged += (_, e) => refreshes += e.PropertyName == string.Empty ? 1 : 0;

        await ViewModel.CheckNowCommand.ExecuteAsync(null);

        // Every text follows from the state of the service, so all of them are refreshed when it changes.
        Assert.True(refreshes > 0);
        Assert.Equal("Version 1.1.0 is available", ViewModel.Headline);
        Assert.True(ViewModel.IsAvailable);
        Assert.True(ViewModel.HasUpdate);
        Assert.Equal("Download update 1.1.0", ViewModel.TrayActionText);
        Assert.Equal("What's new in 1.1.0", ViewModel.ReleaseNotesTitle);
        Assert.Empty(ViewModel.ReleaseNotes);
        Assert.True(ViewModel.LacksReleaseNotes);
        Assert.Empty(ViewModel.Highlights);
        Assert.False(ViewModel.IsInstallActionVisible);
        Assert.False(ViewModel.CheckNowCommand.CanExecute(null));
        Assert.True(ViewModel.DownloadCommand.CanExecute(null));
        Assert.Equal(0, ViewModel.ProgressPercent);
        var zero = 0.0.ToString("0.0", CultureInfo.CurrentCulture);
        Assert.Equal($"{zero} / {zero} MB", ViewModel.ProgressText);

        // The tray entry downloads it, and then offers to install what was downloaded.
        ViewModel.RunTrayAction();
        await WaitUntilAsync(() => ViewModel.IsReady);
        Assert.Equal(1, _context.Feed.Downloads);
        Assert.Equal("Install update 1.1.0", ViewModel.TrayActionText);
    }

    [Fact]
    public async Task AnUpdateThatIsDownloaded_IsOfferedForInstallingNowOrLater()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0", "## New\n* Faster polling\n");
        await _context.Service.CheckAsync(userInitiated: false);

        Assert.Equal("Version 1.1.0 is ready to install", ViewModel.Headline);
        Assert.Equal("Installed: 1.0.0 · downloaded", ViewModel.CardSubtitle);
        Assert.False(ViewModel.HasStatus);
        Assert.True(ViewModel.IsInstallActionVisible);
        Assert.Equal(["New", "Faster polling"], ViewModel.ReleaseNotes.Select(line => line.Text));
        Assert.InRange(ViewModel.ProgressPercent, 1, 100);
        Assert.True(ViewModel.RestartAndInstallCommand.CanExecute(null));
        Assert.False(ViewModel.DownloadCommand.CanExecute(null));

        // Put off, the card is out of the way for good, also for a later look at the state.
        ViewModel.DismissCardCommand.Execute(null);
        Assert.False(ViewModel.IsCardVisible);
        Assert.True(ViewModel.IsReady);

        ViewModel.RunTrayAction();
        Assert.EndsWith("Meerkat.exe", Assert.Single(_context.Installer.Installed));
    }

    [Fact]
    public async Task WhereInstallingNeedsAnAdministrator_TheUserIsToldBeforehand()
    {
        _context.Installer.NeedsAdministrator = true;
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);

        Assert.Equal(
            "Meerkat is in a folder only administrators may change, so Windows will ask for administrator rights.",
            ViewModel.StatusText);

        ViewModel.InstallOnExitCommand.Execute(null);

        Assert.Equal(
            "Will be installed when Meerkat exits. Windows will ask for administrator rights then.",
            ViewModel.StatusText);
        Assert.True(ViewModel.HasStatus);
        Assert.False(ViewModel.IsCardVisible);
    }

    [Fact]
    public async Task AFailedCheck_SaysWhyAndCanBeRepeated()
    {
        _context.Feed.CheckFailure = new IOException("The network is offline.");

        await ViewModel.CheckNowCommand.ExecuteAsync(null);

        Assert.Equal("Update failed", ViewModel.Headline);
        Assert.True(ViewModel.HasStatus);
        Assert.False(ViewModel.HasUpdate);
        Assert.Null(ViewModel.Notice);
        Assert.Null(ViewModel.TrayActionText);
        Assert.True(ViewModel.CheckNowCommand.CanExecute(null));

        // Nothing is known that could be downloaded, so only checking again is offered.
        Assert.False(ViewModel.DownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task ADownloadThatFailed_CanBeTriedAgain()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        _context.Feed.PublishedHash = new string('0', 64);
        await _context.Service.CheckAsync(userInitiated: false);
        Assert.Equal("Update failed", ViewModel.Headline);
        Assert.True(ViewModel.DownloadCommand.CanExecute(null));

        _context.Feed.PublishedHash = null;
        await ViewModel.DownloadCommand.ExecuteAsync(null);

        Assert.True(ViewModel.IsReady);
        Assert.Equal(2, _context.Feed.Downloads);
    }

    [Fact]
    public void ABuildThatCannotUpdateItself_SaysSoAndOffersNothing()
    {
        using var unsupported = new UpdateTestContext(isSupported: false);

        Assert.Equal("Updates are unavailable in this build", unsupported.ViewModel.Headline);
        Assert.Equal("This copy is no download of a release. It is updated the way it got here, such as by building it again.", unsupported.ViewModel.StatusText);
        Assert.False(unsupported.ViewModel.CheckNowCommand.CanExecute(null));
        Assert.False(unsupported.ViewModel.DownloadCommand.CanExecute(null));
        Assert.Null(unsupported.ViewModel.TrayActionText);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}

using System.IO;
using Meerkat.App.Updates;

namespace Meerkat.Tests.App;

/// <summary>A system where Meerkat installs the file of a release as it is, as the disk image on macOS.</summary>
public sealed class UpdateReleaseInstallTests : IDisposable
{
    private const string Asset = "Meerkat-1.1.0-win-x64.zip";

    private readonly UpdateTestContext _context = new(installsRelease: true);

    public void Dispose() => _context.Dispose();

    private string Staged => Path.Combine(_context.StagingDirectory, "1.1.0", Asset);

    private string HandedOver => Path.Combine(_context.DownloadsDirectory, Asset);

    [Fact]
    public async Task TheFileOfTheRelease_IsKeptAsItIs_AndGivenToTheInstaller()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        var restarts = 0;
        _context.Service.RestartRequested += (_, _) => restarts++;

        await _context.Service.CheckAsync(userInitiated: false);

        Assert.Equal(UpdateState.Ready, _context.Service.State);
        Assert.False(_context.Service.HandsOver);
        Assert.True(File.Exists(Staged));
        Assert.Equal("Restart and install", _context.ViewModel.InstallActionText);
        Assert.True(_context.ViewModel.CanInstallOnExit);

        _context.ViewModel.RestartAndInstallCommand.Execute(null);

        Assert.Equal([Staged], _context.Installer.Installed);
        Assert.Equal(1, restarts);
        Assert.False(Directory.Exists(_context.DownloadsDirectory));
    }

    [Fact]
    public async Task AnInstallationThatFails_HandsTheDownloadOverInstead()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);
        _context.Installer.InstallFailure = new InvalidOperationException("The new app is signed by nobody.");
        var restarts = 0;
        _context.Service.RestartRequested += (_, _) => restarts++;

        _context.ViewModel.RestartAndInstallCommand.Execute(null);

        Assert.Equal(0, restarts);
        Assert.Equal(UpdateState.Ready, _context.Service.State);
        Assert.True(_context.Service.HandsOver);
        Assert.True(File.Exists(HandedOver));
        Assert.False(File.Exists(Staged));
        Assert.Equal("Show the download", _context.ViewModel.InstallActionText);
        Assert.False(_context.ViewModel.CanInstallOnExit);
        Assert.Contains("signed by nobody", _context.ViewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains("folder for downloads", _context.ViewModel.StatusText, StringComparison.Ordinal);

        // From then on the button brings the user to the file.
        _context.ViewModel.RestartAndInstallCommand.Execute(null);
        Assert.Equal([HandedOver], _context.HandOver.Shown);
    }

    // The card is where the button was pressed, so it is where the user looks for what came of it.
    [Fact]
    public async Task AfterAnInstallationThatFails_TheCardStays_AndSaysWhy()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);
        _context.Installer.InstallFailure = new InvalidOperationException("The new app is signed by nobody.");

        _context.ViewModel.RestartAndInstallCommand.Execute(null);

        Assert.True(_context.ViewModel.IsCardVisible);
        Assert.Equal("Meerkat 1.1.0 is downloaded", _context.ViewModel.CardTitle);
        Assert.Contains("signed by nobody", _context.ViewModel.CardSubtitle, StringComparison.Ordinal);

        // Brought to the download, the user has seen that it is there, and the card goes.
        _context.ViewModel.RestartAndInstallCommand.Execute(null);
        Assert.Equal([HandedOver], _context.HandOver.Shown);
        Assert.False(_context.ViewModel.IsCardVisible);
    }

    [Fact]
    public async Task InstallingWhenMeerkatExits_IsOffered_AndAFailureThenHandsOverToo()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);
        _context.ViewModel.InstallOnExitCommand.Execute(null);
        _context.Installer.InstallFailure = new IOException("The folder cannot be written to.");

        _context.Service.InstallPendingOnExit();

        Assert.True(File.Exists(HandedOver));
        Assert.False(_context.Service.InstallOnExit);
    }

    [Fact]
    public async Task ADownloadOfAnEarlierSession_IsTakenAgain()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);

        using var later = new UpdateTestContext(previousSession: _context, installsRelease: true);
        later.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await later.Service.CheckAsync(userInitiated: false);

        Assert.Equal(UpdateState.Ready, later.Service.State);
        Assert.Equal(0, later.Feed.Downloads);
        Assert.False(later.Service.HandsOver);
    }

    // Else every start would fetch the file again, fail to install it again, and hand it over again.
    [Fact]
    public async Task WhatAnEarlierSessionHandedOver_IsNotFetchedAndTriedAgain()
    {
        _context.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _context.Service.CheckAsync(userInitiated: false);
        _context.Installer.InstallFailure = new InvalidOperationException("no");
        _context.ViewModel.RestartAndInstallCommand.Execute(null);

        using var later = new UpdateTestContext(previousSession: _context, installsRelease: true);
        later.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await later.Service.CheckAsync(userInitiated: false);

        Assert.Equal(UpdateState.Ready, later.Service.State);
        Assert.Equal(0, later.Feed.Downloads);
        Assert.True(later.Service.HandsOver);
        Assert.Equal("Show the download", later.ViewModel.InstallActionText);
    }
}

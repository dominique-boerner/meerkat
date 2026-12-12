using System.IO;
using System.IO.Compression;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Meerkat.App.Diagnostics;
using Meerkat.App.Settings;
using Meerkat.Platform;

namespace Meerkat.App.Updates;

public enum UpdateState
{
    /// <summary>This build has nothing to do with updates: it neither replaces itself nor is it handed a download.</summary>
    Unsupported,

    /// <summary>No newer version is known.</summary>
    Idle,
    Checking,

    /// <summary>A newer version exists but has not been downloaded.</summary>
    Available,
    Downloading,

    /// <summary>The newer version is downloaded and verified: ready to be installed, or handed to the user.</summary>
    Ready,
    Failed,
}

public sealed partial class UpdateService(
    IReleaseFeed feed,
    IUpdateInstaller installer,
    IUpdateHandOver handOver,
    SettingsService settings,
    UpdateEnvironment environment,
    ErrorLog errorLog) : ObservableObject
{
    private const string ExtractedDirectoryName = "app";
    private const string VerifiedMarkerName = ".verified";

    // In the marker of a download whose signature was checked.
    private const string SignedMark = "signed";

    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    // Asked once: finding out means trying to write into the program folder.
    private readonly Lazy<bool> _needsAdministrator = new(() => installer.NeedsAdministrator);

    private CancellationTokenSource? _downloadCancellation;
    // The new executable where Meerkat installs it; the file in the folder for downloads where it is handed over.
    private string? _stagedExecutable;
    private bool _isChecking;

    [ObservableProperty]
    private UpdateState _state = installer.IsSupported || CanHandOver(installer, handOver, environment) ? UpdateState.Idle : UpdateState.Unsupported;

    [ObservableProperty]
    private ReleaseInfo? _release;

    [ObservableProperty]
    private long _downloadedBytes;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _installOnExit;

    /// <summary>
    /// True where Meerkat does not put a new version in place itself: it downloads the file of the
    /// release, checks it, and puts it into the folder for downloads of the user. It becomes true
    /// as well where Meerkat tried to install the file of a release and could not.
    /// </summary>
    [ObservableProperty]
    private bool _handsOver = CanHandOver(installer, handOver, environment);

    /// <summary>Raised after the new executable is in place and the application should restart.</summary>
    public event EventHandler? RestartRequested;

    public SemanticVersion InstalledVersion => environment.InstalledVersion;

    /// <summary>What the user does with a download that was handed over, in a sentence.</summary>
    public string HandOverInstruction => HandsOver ? handOver.Instruction : string.Empty;

    private bool RequiresSignature => environment.SigningKeys is { Count: > 0 };

    // Where the installer takes the file of a release as it is, such as a disk image, and not what the
    // archive for Windows unpacks to. Which file that is, is what the hand-over knows.
    private bool InstallsRelease => !HandsOver && installer.IsSupported && installer.InstallsRelease && handOver.IsSupported;

    /// <summary>True where installing makes Windows ask for administrator rights.</summary>
    public bool NeedsAdministrator => !HandsOver && _needsAdministrator.Value;

    /// <summary>Checks at startup and then once a day for as long as the application runs.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (State == UpdateState.Unsupported)
        {
            return;
        }

        RemoveObsoleteFiles();
        try
        {
            await Task.Delay(StartupDelay, cancellationToken);
            while (true)
            {
                if (settings.Current.Updates.CheckAutomatically)
                {
                    await CheckAsync(userInitiated: false);
                }

                await Task.Delay(CheckInterval, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Application is shutting down.
        }
    }

    public async Task CheckAsync(bool userInitiated)
    {
        if (_isChecking || State is UpdateState.Unsupported or UpdateState.Downloading)
        {
            return;
        }

        _isChecking = true;
        var previousState = State;
        try
        {
            // Background checks stay invisible so that a known update does not flicker in the UI once a day.
            if (userInitiated)
            {
                ErrorMessage = null;
                State = UpdateState.Checking;
            }

            var preferences = settings.Current.Updates;
            var latest = await feed.GetLatestAsync(
                preferences.Channel == UpdateChannel.Prerelease,
                environment.IsSelfContained,
                CancellationToken.None);

            if (latest is null || latest.Version <= InstalledVersion)
            {
                Release = null;
                _stagedExecutable = null;
                State = UpdateState.Idle;
                return;
            }

            if (previousState == UpdateState.Ready && Release?.Version == latest.Version && _stagedExecutable is not null)
            {
                State = UpdateState.Ready;
                return;
            }

            Release = latest;
            _stagedExecutable = FindVerifiedDownload(latest);
            State = _stagedExecutable is null ? UpdateState.Available : UpdateState.Ready;
        }
        catch (Exception exception)
        {
            errorLog.Write("Update check failed", exception);
            if (userInitiated)
            {
                ErrorMessage = $"The update check failed: {exception.Message}";
                State = UpdateState.Failed;
            }
            else
            {
                // Being offline is normal; a silent check keeps whatever was known before.
                State = previousState;
            }

            return;
        }
        finally
        {
            _isChecking = false;
        }

        if (State == UpdateState.Available && settings.Current.Updates.DownloadInBackground)
        {
            await DownloadAsync();
        }
    }

    public async Task DownloadAsync()
    {
        if (Release is not { } release || State is not (UpdateState.Available or UpdateState.Failed))
        {
            return;
        }

        _downloadCancellation = new CancellationTokenSource();
        var cancellationToken = _downloadCancellation.Token;
        var progress = new Progress<long>(bytes => DownloadedBytes = bytes);

        DownloadedBytes = 0;
        ErrorMessage = null;
        State = UpdateState.Downloading;
        try
        {
            _stagedExecutable = await Task.Run(() => StageAsync(release, progress, cancellationToken), cancellationToken);
            State = UpdateState.Ready;
        }
        catch (OperationCanceledException)
        {
            State = UpdateState.Available;
        }
        catch (Exception exception)
        {
            errorLog.Write($"Downloading update {release.Version} failed", exception);
            ErrorMessage = $"The download failed: {exception.Message}";
            State = UpdateState.Failed;
        }
        finally
        {
            _downloadCancellation.Dispose();
            _downloadCancellation = null;
        }
    }

    public void CancelDownload() => _downloadCancellation?.Cancel();

    /// <summary>
    /// Installs the downloaded update and asks the application to restart. Where the download is handed
    /// over, it brings the user to it instead.
    /// </summary>
    public void RestartAndInstall()
    {
        if (HandsOver)
        {
            ShowDownload();
        }
        else if (TryInstall())
        {
            RestartRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Installs a pending update while the application exits, if the user asked for that.</summary>
    public void InstallPendingOnExit()
    {
        if (InstallOnExit)
        {
            TryInstall();
        }
    }

    /// <summary>Brings the user to a download that was handed over: opens it, or shows it among the files.</summary>
    public void ShowDownload()
    {
        if (!HandsOver || State != UpdateState.Ready || _stagedExecutable is null)
        {
            return;
        }

        try
        {
            handOver.Show(_stagedExecutable);
        }
        catch (Exception exception)
        {
            // The download is still there and still good, so the state stays; only this is said.
            errorLog.Write("Showing the downloaded update failed", exception);
            ErrorMessage = $"The download is at {_stagedExecutable}, but it could not be shown: {exception.Message}";
        }
    }

    // A copy without a version is no download of a release, wherever it runs from.
    private static bool CanHandOver(IUpdateInstaller installer, IUpdateHandOver handOver, UpdateEnvironment environment) =>
        !installer.IsSupported && handOver.IsSupported && environment.InstalledVersion is not { Major: 0, Minor: 0, Patch: 0 };

    private bool TryInstall()
    {
        if (HandsOver || State != UpdateState.Ready || _stagedExecutable is null)
        {
            return false;
        }

        try
        {
            installer.Install(_stagedExecutable);
            return true;
        }
        catch (Exception exception)
        {
            errorLog.Write("Installing the update failed", exception);
            if (InstallsRelease && TryHandOver(_stagedExecutable, exception.Message))
            {
                return false;
            }

            ErrorMessage = $"The update could not be installed: {exception.Message}";
            State = UpdateState.Failed;
            return false;
        }
    }

    /// <summary>
    /// The file of the release that Meerkat could not install is good all the same: it goes into the
    /// folder for downloads, and from then on this copy hands its downloads over.
    /// </summary>
    private bool TryHandOver(string staged, string reason)
    {
        try
        {
            var downloads = handOver.DownloadsDirectory;
            Directory.CreateDirectory(downloads);
            var handedOver = Path.Combine(downloads, Path.GetFileName(staged));
            File.Move(staged, handedOver, overwrite: true);
            _stagedExecutable = handedOver;
            InstallOnExit = false;
            HandsOver = true;
            ErrorMessage = $"Meerkat could not install the update itself: {reason} The download is in your folder for downloads. {handOver.Instruction}";
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            errorLog.Write("Handing over the update that could not be installed failed", exception);
            return false;
        }
    }

    private async Task<string> StageAsync(ReleaseInfo release, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var directory = GetStagingDirectory(release);
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        Directory.CreateDirectory(directory);

        // Asked first: an archive that cannot be trusted anyway need not be downloaded.
        var checksums = await ReadChecksumsAsync(release, directory, cancellationToken).ConfigureAwait(false);
        var archivePath = Path.Combine(directory, release.AssetName);
        await feed.DownloadAsync(release.AssetUrl, archivePath, progress, cancellationToken).ConfigureAwait(false);

        var expectedHash = ChecksumFile.FindHash(checksums, release.AssetName)
            ?? throw new InvalidDataException($"The release provides no checksum for {release.AssetName}.");
        if (!string.Equals(expectedHash, ChecksumFile.ComputeHash(archivePath), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The downloaded file does not match its published checksum.");
        }

        if (HandsOver)
        {
            // Nothing is unpacked: the user gets the file as the release has it, where downloads go.
            var downloads = handOver.DownloadsDirectory;
            Directory.CreateDirectory(downloads);
            var handedOver = Path.Combine(downloads, release.AssetName);
            File.Move(archivePath, handedOver, overwrite: true);
            await WriteMarkerAsync(directory, expectedHash, cancellationToken).ConfigureAwait(false);
            return handedOver;
        }

        if (InstallsRelease)
        {
            // The installer takes the file as the release has it, and judges what is in it by itself.
            await WriteMarkerAsync(directory, expectedHash, cancellationToken).ConfigureAwait(false);
            return archivePath;
        }

        var extractedDirectory = Path.Combine(directory, ExtractedDirectoryName);
        ZipFile.ExtractToDirectory(archivePath, extractedDirectory);
        if (!NeedsAdministrator)
        {
            // With administrator rights the program checks the archive once more by itself; nobody else needs it.
            File.Delete(archivePath);
        }

        var executable = Path.Combine(extractedDirectory, StagedUpdate.ExecutableName);
        if (!File.Exists(executable))
        {
            throw new InvalidDataException($"The release archive does not contain {StagedUpdate.ExecutableName}.");
        }

        await WriteMarkerAsync(directory, expectedHash, cancellationToken).ConfigureAwait(false);
        return executable;
    }

    private Task WriteMarkerAsync(string directory, string hash, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(Path.Combine(directory, VerifiedMarkerName), RequiresSignature ? $"{hash}\n{SignedMark}" : hash, cancellationToken);

    /// <summary>
    /// The published checksums; with a signing key built in, only if their signature is right. Both are then
    /// kept in <paramref name="directory"/> as they were published, for the check with administrator rights.
    /// </summary>
    private async Task<string> ReadChecksumsAsync(ReleaseInfo release, string directory, CancellationToken cancellationToken)
    {
        if (environment.SigningKeys is not { Count: > 0 } keys)
        {
            return await feed.GetTextAsync(release.ChecksumsUrl, cancellationToken).ConfigureAwait(false);
        }

        if (release.SignatureUrl is null)
        {
            throw new InvalidDataException("The release is not signed.");
        }

        var checksums = await feed.GetBytesAsync(release.ChecksumsUrl, cancellationToken).ConfigureAwait(false);
        var signature = await feed.GetBytesAsync(release.SignatureUrl, cancellationToken).ConfigureAwait(false);
        if (!UpdateSignature.IsValid(keys, checksums, signature))
        {
            throw new InvalidDataException("The signature of the release does not match.");
        }

        await File.WriteAllBytesAsync(Path.Combine(directory, GitHubReleaseParser.ChecksumsFileName), checksums, cancellationToken).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Combine(directory, GitHubReleaseParser.SignatureFileName), signature, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(checksums);
    }

    /// <summary>Reuses a download from an earlier session so it does not have to be fetched again.</summary>
    private string? FindVerifiedDownload(ReleaseInfo release)
    {
        var directory = GetStagingDirectory(release);
        var marker = Path.Combine(directory, VerifiedMarkerName);
        if (HandsOver)
        {
            return FindHandedOverDownload(release, marker);
        }

        if (InstallsRelease)
        {
            var file = Path.Combine(directory, release.AssetName);
            if (File.Exists(marker) && File.Exists(file) && (!RequiresSignature || File.ReadLines(marker).Contains(SignedMark)))
            {
                return file;
            }

            // An earlier session could not install it and handed it over: it is not fetched and tried again.
            if (FindHandedOverDownload(release, marker) is { } handedOver)
            {
                HandsOver = true;
                return handedOver;
            }

            return null;
        }

        var executable = Path.Combine(directory, ExtractedDirectoryName, StagedUpdate.ExecutableName);
        if (!File.Exists(marker) || !File.Exists(executable))
        {
            return null;
        }

        if (!RequiresSignature)
        {
            return executable;
        }

        // A download an earlier version without a key left behind has had no signature checked. And one that an
        // earlier version left without its archive has nothing the check with administrator rights could start from.
        return File.ReadLines(marker).Contains(SignedMark) && (!NeedsAdministrator || HasPublishedFiles(release, directory)) ? executable : null;
    }

    /// <summary>
    /// A download that was handed over lies where the user can change or remove it, so it only counts
    /// while it is still the file that was checked.
    /// </summary>
    private string? FindHandedOverDownload(ReleaseInfo release, string marker)
    {
        try
        {
            var handedOver = Path.Combine(handOver.DownloadsDirectory, release.AssetName);
            if (!File.Exists(marker) || !File.Exists(handedOver))
            {
                return null;
            }

            var lines = File.ReadAllLines(marker);
            var isChecked = lines.Length > 0
                && string.Equals(lines[0], ChecksumFile.ComputeHash(handedOver), StringComparison.OrdinalIgnoreCase)
                && (!RequiresSignature || lines.Contains(SignedMark));
            return isChecked ? handedOver : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool HasPublishedFiles(ReleaseInfo release, string directory) =>
        File.Exists(Path.Combine(directory, release.AssetName))
        && File.Exists(Path.Combine(directory, GitHubReleaseParser.ChecksumsFileName))
        && File.Exists(Path.Combine(directory, GitHubReleaseParser.SignatureFileName));

    private string GetStagingDirectory(ReleaseInfo release) =>
        Path.Combine(environment.StagingDirectory, release.Version.ToString());

    private void RemoveObsoleteFiles()
    {
        installer.RemoveLeftovers();
        try
        {
            if (!Directory.Exists(environment.StagingDirectory))
            {
                return;
            }

            foreach (var directory in Directory.GetDirectories(environment.StagingDirectory))
            {
                if (!SemanticVersion.TryParse(Path.GetFileName(directory), out var version) || version <= InstalledVersion)
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            errorLog.Write("Removing old update downloads failed", exception);
        }
    }
}

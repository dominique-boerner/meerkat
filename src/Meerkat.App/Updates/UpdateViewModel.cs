using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Settings;

namespace Meerkat.App.Updates;

/// <summary>Presents the update state to the overlay card, the settings page and the tray menu.</summary>
public sealed partial class UpdateViewModel : ObservableObject
{
    private const int MaxHighlights = 3;
    private const double BytesPerMegabyte = 1024 * 1024;

    private readonly UpdateService _service;
    private readonly SettingsService _settings;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardVisible))]
    private bool _isCardDismissed;

    public UpdateViewModel(UpdateService service, SettingsService settings)
    {
        _service = service;
        _settings = settings;
        _service.PropertyChanged += (_, _) => Refresh();
    }

    public bool IsSupported => _service.State != UpdateState.Unsupported;

    public bool IsAvailable => _service.State == UpdateState.Available;

    public bool IsDownloading => _service.State == UpdateState.Downloading;

    public bool IsReady => _service.State == UpdateState.Ready;

    /// <summary>
    /// True where Meerkat does not install a new version itself: it puts the download where the user
    /// finds it, and says what to do with it.
    /// </summary>
    public bool HandsOver => _service.HandsOver;

    /// <summary>What the button does that takes a version that is ready: installs it, or shows the download.</summary>
    public string InstallActionText => HandsOver ? "Show the download" : "Restart and install";

    /// <summary>Installing when Meerkat exits is only offered where Meerkat installs.</summary>
    public bool CanInstallOnExit => IsReady && !HandsOver;

    /// <summary>True while a newer version is known, whether downloaded or not.</summary>
    public bool HasUpdate => _service.State is UpdateState.Available or UpdateState.Downloading or UpdateState.Ready;

    public bool IsCardVisible => IsReady && !IsCardDismissed && !_service.InstallOnExit;

    /// <summary>The install action is shown while downloading too, disabled, so the layout does not jump.</summary>
    public bool IsInstallActionVisible => IsDownloading || IsReady;

    public bool CanDownload => _service.Release is not null && _service.State is UpdateState.Available or UpdateState.Failed;

    public bool CanCheck => _service.State is UpdateState.Idle or UpdateState.Failed;

    public string Headline => _service.State switch
    {
        UpdateState.Unsupported => "Updates are unavailable in this build",
        UpdateState.Checking => "Checking for updates …",
        UpdateState.Available or UpdateState.Downloading => $"Version {VersionText} is available",
        UpdateState.Ready when HandsOver => $"Version {VersionText} is downloaded",
        UpdateState.Ready => $"Version {VersionText} is ready to install",
        UpdateState.Failed => "Update failed",
        _ => "Meerkat is up to date",
    };

    public string InstalledVersion => _service.InstalledVersion.ToString();

    public string Subtitle => $"Installed: {_service.InstalledVersion} · Channel: {ChannelText}";

    public string StatusText => _service.State switch
    {
        UpdateState.Unsupported => "This copy is no download of a release. It is updated the way it got here, such as by building it again.",
        UpdateState.Downloading => "Downloading …",

        // What went wrong when the download was to be shown stands in place of what to do with it.
        UpdateState.Ready when HandsOver => _service.ErrorMessage ?? _service.HandOverInstruction,
        UpdateState.Ready when _service.InstallOnExit && _service.NeedsAdministrator => "Will be installed when Meerkat exits. Windows will ask for administrator rights then.",
        UpdateState.Ready when _service.InstallOnExit => "Will be installed when Meerkat exits.",
        UpdateState.Ready when _service.NeedsAdministrator => "Meerkat is in a folder only administrators may change, so Windows will ask for administrator rights.",
        UpdateState.Failed => _service.ErrorMessage ?? string.Empty,
        _ => string.Empty,
    };

    public bool HasStatus => StatusText.Length > 0;

    public string ProgressText
    {
        get
        {
            var culture = CultureInfo.CurrentCulture;
            var total = _service.Release?.AssetSize ?? 0;
            return $"{(_service.DownloadedBytes / BytesPerMegabyte).ToString("0.0", culture)}"
                + $" / {(total / BytesPerMegabyte).ToString("0.0", culture)} MB";
        }
    }

    public double ProgressPercent =>
        _service.Release is { AssetSize: > 0 } release
            ? Math.Clamp(100.0 * _service.DownloadedBytes / release.AssetSize, 0, 100)
            : 0;

    public string CardTitle => HandsOver ? $"Meerkat {VersionText} is downloaded" : $"Meerkat {VersionText} is ready";

    // As in the status: what went wrong stands in place of what to do with the download.
    public string CardSubtitle => HandsOver ? _service.ErrorMessage ?? _service.HandOverInstruction : $"Installed: {_service.InstalledVersion} · downloaded";

    public IReadOnlyList<string> Highlights =>
        ReleaseNotesFormatter.GetHighlights(_service.Release?.Notes ?? string.Empty, MaxHighlights);

    /// <summary>Names the version the notes are about: the newer one while there is one, else the one that runs.</summary>
    public string ReleaseNotesTitle => $"What's new in {(HasUpdate ? VersionText : InstalledVersion)}";

    /// <summary>
    /// What the newer version brings, as its release says; without a newer one, what the version that
    /// runs brought, as the changelog it was built with says. Empty if neither says anything.
    /// </summary>
    public IReadOnlyList<ReleaseNoteLine> ReleaseNotes =>
        ReleaseNotesFormatter.ToLines(HasUpdate ? _service.Release?.Notes ?? string.Empty : Changelog.Of(InstalledVersion));

    public bool HasReleaseNotes => ReleaseNotes.Count > 0;

    /// <summary>Said in place of the notes of a newer version whose release has none.</summary>
    public bool LacksReleaseNotes => HasUpdate && !HasReleaseNotes;

    /// <summary>Short status for places that only have room for a hint; null when there is nothing to report.</summary>
    public string? Notice => _service.State switch
    {
        UpdateState.Ready when HandsOver => $"Update {VersionText} downloaded",
        UpdateState.Ready => $"Update {VersionText} ready",
        UpdateState.Available or UpdateState.Downloading => $"Update {VersionText} available",
        _ => null,
    };

    public string? TrayActionText => _service.State switch
    {
        UpdateState.Ready when HandsOver => $"Show update {VersionText}",
        UpdateState.Ready => $"Install update {VersionText}",
        UpdateState.Available => $"Download update {VersionText}",
        UpdateState.Downloading => $"Downloading update {VersionText} …",
        _ => null,
    };

    private string VersionText => _service.Release?.Version.ToString() ?? string.Empty;

    private string ChannelText => _settings.Current.Updates.Channel == UpdateChannel.Prerelease ? "Pre-release" : "Stable";

    /// <summary>Runs whatever the tray entry currently offers.</summary>
    public void RunTrayAction()
    {
        if (IsReady)
        {
            _service.RestartAndInstall();
        }
        else if (IsAvailable)
        {
            _ = _service.DownloadAsync();
        }
    }

    public void Refresh()
    {
        // Every text here derives from the service state, so all bindings are refreshed together.
        OnPropertyChanged(string.Empty);
        CheckNowCommand.NotifyCanExecuteChanged();
        DownloadCommand.NotifyCanExecuteChanged();
        CancelDownloadCommand.NotifyCanExecuteChanged();
        RestartAndInstallCommand.NotifyCanExecuteChanged();
        InstallOnExitCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private Task CheckNowAsync() => _service.CheckAsync(userInitiated: true);

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private Task DownloadAsync() => _service.DownloadAsync();

    [RelayCommand(CanExecute = nameof(IsDownloading))]
    private void CancelDownload() => _service.CancelDownload();

    [RelayCommand(CanExecute = nameof(IsReady))]
    private void RestartAndInstall()
    {
        // Asked before: an installation that fails hands the download over too, and the card has to say so.
        var showsTheDownload = HandsOver;
        _service.RestartAndInstall();

        // Whoever was brought to the download has seen that it is there; the card has said its piece.
        if (showsTheDownload)
        {
            IsCardDismissed = true;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallOnExit))]
    private void InstallOnExit()
    {
        _service.InstallOnExit = true;
        IsCardDismissed = true;
    }

    [RelayCommand]
    private void DismissCard() => IsCardDismissed = true;

    [RelayCommand]
    private void OpenReleaseNotes()
    {
        // Only ever hand a web address to the shell, never an arbitrary string from the release data.
        if (_service.Release?.PageUrl is { } url && url.StartsWith("https://github.com/", StringComparison.Ordinal))
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
    }
}

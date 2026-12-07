using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Plugins;

namespace Meerkat.App.SettingsUi;

/// <summary>A plugin of the registry as the settings show it, with what stands against using it here.</summary>
public sealed partial class ListedPluginViewModel : ObservableObject
{
    private readonly PluginDescription _plugin;
    private readonly PluginInstaller? _installer;
    private readonly Action<Uri> _open;
    private readonly string _searched;

    /// <summary>True while the card asks whether the plugin is really to be installed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    private bool _isConfirming;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    private bool _isInstalling;

    /// <summary>True once the plugin was fetched: it moves in when Meerkat starts the next time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall), nameof(Waiting))]
    private bool _isStaged;

    /// <summary>Why it could not be installed; null if nothing went wrong.</summary>
    [ObservableProperty]
    private string? _error;

    /// <param name="plugin">An entry of the list, which has a repository.</param>
    /// <param name="installedVersion">The version that is installed, as far as it is known.</param>
    /// <param name="platform">The system Meerkat runs on, as the registry names it.</param>
    /// <param name="contracts">The major version of the contracts this Meerkat brings.</param>
    /// <param name="installer">Fetches the plugin; null where nothing is installed from the list.</param>
    public ListedPluginViewModel(
        PluginDescription plugin,
        bool isInstalled,
        string platform,
        int contracts,
        Action<Uri> open,
        string? installedVersion = null,
        PluginInstaller? installer = null,
        bool isStaged = false)
    {
        _plugin = plugin;
        _installer = installer;
        _open = open;
        _isStaged = isStaged;
        Name = plugin.Name;
        Initial = char.ToUpper(plugin.Name[0], CultureInfo.InvariantCulture).ToString();
        Author = $"by {plugin.Author}";
        Description = plugin.Description;
        Repository = plugin.Repository!;
        Version = plugin.Version;
        Platforms = string.Join(" · ", plugin.Platforms.Select(Title));
        IsInstalled = isInstalled;
        IsNewer = isInstalled && Number(plugin.Version) is { } offered && Number(installedVersion) is { } installed && offered > installed;
        _searched = string.Join('\n', plugin.Name, plugin.Author, plugin.Description, plugin.Id);
        if (plugin.Contracts != contracts && RunsOn(plugin, platform) != PlatformFit.No)
        {
            Fits = false;
            Note = $"Built for the contracts in version {plugin.Contracts}, this Meerkat brings {contracts}.";
        }
        else if (RunsOn(plugin, platform) == PlatformFit.No)
        {
            Fits = false;
            Note = $"Runs on {string.Join(" and ", plugin.Platforms.Select(Title))} only.";
        }
        else if (RunsOn(plugin, platform) == PlatformFit.Likely)
        {
            Note = $"Built for Linux and not tried on {Title(platform)} by its author. Most of it should work here; what asks Linux itself will not.";
        }
    }

    private enum PlatformFit
    {
        No,

        /// <summary>The author did not name the system, but one whose plugins usually run on it as well.</summary>
        Likely,

        Yes,
    }

    // A plugin is .NET and runs wherever Meerkat does, unless it asks the system itself. What was written
    // for Linux mostly asks for what every Unix has, so macOS takes it; what was written for Windows alone does not.
    private static PlatformFit RunsOn(PluginDescription plugin, string platform) =>
        plugin.Platforms.Contains(platform, StringComparer.Ordinal) ? PlatformFit.Yes
        : platform == "macos" && plugin.Platforms.Contains("linux", StringComparer.Ordinal) ? PlatformFit.Likely
        : PlatformFit.No;

    public string Id => _plugin.Id;

    public string Name { get; }

    /// <summary>The first letter of the name, which stands where a picture would.</summary>
    public string Initial { get; }

    public string Author { get; }

    public string Description { get; }

    public Uri Repository { get; }

    /// <summary>The version the list offers; null where the entry names none.</summary>
    public string? Version { get; }

    /// <summary>The systems the plugin runs on, as the card names them.</summary>
    public string Platforms { get; }

    public bool IsInstalled { get; }

    /// <summary>True if the list offers a later version than the one that is installed.</summary>
    public bool IsNewer { get; }

    /// <summary>False if the plugin is not for this system or not for the contracts of this Meerkat.</summary>
    public bool Fits { get; } = true;

    /// <summary>Why the plugin does not fit, or what to know before installing one that may; null if there is nothing to say.</summary>
    public string? Note { get; }

    /// <summary>
    /// True if the plugin can be fetched now: the entry names what to fetch, it fits, and it is not
    /// there already in the version that is offered.
    /// </summary>
    public bool CanInstall =>
        _installer is not null && _plugin.Download is not null && Fits
        && (!IsInstalled || IsNewer)
        && !IsConfirming && !IsInstalling && !IsStaged;

    public string InstallText => IsNewer ? "Update" : "Install";

    public string Question =>
        $"{InstallText} {Name}{(Version is null ? null : " " + Version)} from {_plugin.Download?.Url.Host}? " +
        "A plugin runs with your permissions, and nobody reviewed this one. Read its source first.";

    public string Waiting => IsNewer ? "Is updated when Meerkat restarts." : "Is installed when Meerkat restarts.";

    /// <summary>Whether every word of the search is found in the name, the author, the description or the Id.</summary>
    public bool Matches(string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => _searched.Contains(word, StringComparison.OrdinalIgnoreCase));

    [RelayCommand]
    private void Open() => _open(Repository);

    [RelayCommand]
    private void Install()
    {
        Error = null;
        IsConfirming = CanInstall;
    }

    [RelayCommand]
    private void CancelInstall() => IsConfirming = false;

    [RelayCommand]
    private async Task ConfirmInstallAsync(CancellationToken cancellationToken)
    {
        IsConfirming = false;
        if (_installer is null || IsInstalling)
        {
            return;
        }

        IsInstalling = true;
        try
        {
            await _installer.StageAsync(_plugin, cancellationToken);
            IsStaged = true;
        }
        catch (PluginInstallException exception)
        {
            Error = exception.Message;
        }
        catch (OperationCanceledException)
        {
            Error = "It was not installed: the settings were closed before it was fetched.";
        }
        finally
        {
            IsInstalling = false;
        }
    }

    /// <summary>Takes back an installation that waits for the restart.</summary>
    [RelayCommand]
    private void Discard()
    {
        try
        {
            _installer?.Discard(_plugin.Id);
            IsStaged = false;
        }
        catch (PluginInstallException exception)
        {
            Error = exception.Message;
        }
    }

    private static string Title(string platform) => platform switch
    {
        "windows" => "Windows",
        "linux" => "Linux",
        "macos" => "macOS",
        _ => platform,
    };

    // The numbers of a version, without what follows them: "1.4.0-preview.2" counts as 1.4.0.
    private static Version? Number(string? version) =>
        System.Version.TryParse(version?.Split('-', '+')[0], out var number) ? number : null;
}

/// <summary>
/// The plugins others built, from the registry of Meerkat. The website is asked for the list when
/// the user wants it and not before: Meerkat contacts nobody on its own for it. What was read is
/// kept, so that it is there the next time without asking again.
/// </summary>
public sealed partial class PluginRegistryViewModel : ObservableObject
{
    private readonly IPluginListSource _source;
    private readonly IPluginListStore? _store;
    private readonly Func<DateTimeOffset> _now;
    private readonly IReadOnlySet<string> _installed;
    private readonly string _platform;
    private readonly int _contracts;
    private readonly Action<Uri> _open;
    private readonly Func<string, string?>? _versionOf;
    private readonly PluginInstaller? _installer;
    private IReadOnlyList<PluginDescription> _plugins = [];
    private List<ListedPluginViewModel> _cards = [];
    private DateTimeOffset? _readAt;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(Origin))]
    private bool _isLoaded;

    /// <summary>Why there is no list, or that it is empty; null while there is nothing to say.</summary>
    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _failed;

    /// <summary>What the list is searched for; empty shows all of it.</summary>
    [ObservableProperty]
    private string _query = string.Empty;

    /// <summary>True while the search leaves nothing of a list that has entries.</summary>
    [ObservableProperty]
    private bool _nothingFound;

    /// <param name="installed">The names of the plugins that are installed.</param>
    /// <param name="open">Opens the repository of a plugin in the browser.</param>
    /// <param name="store">Keeps the list between two times it is asked for; null keeps nothing.</param>
    /// <param name="now">Tells the time, in place of the clock; left out everywhere but in tests.</param>
    /// <param name="versionOf">Tells the version of a plugin that is installed, as far as it is known.</param>
    /// <param name="installer">Fetches a plugin when the user asks for it; null where the list only links.</param>
    public PluginRegistryViewModel(
        IPluginListSource source,
        IEnumerable<string> installed,
        string platform,
        int contracts,
        Action<Uri> open,
        IPluginListStore? store = null,
        Func<DateTimeOffset>? now = null,
        Func<string, string?>? versionOf = null,
        PluginInstaller? installer = null)
    {
        _source = source;
        _store = store;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _installed = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
        _platform = platform;
        _contracts = contracts;
        _open = open;
        _versionOf = versionOf;
        _installer = installer;
        if (store?.Load() is { } kept)
        {
            try
            {
                Show(PluginList.Parse(kept.Text), kept.ReadAt);
            }
            catch (FormatException)
            {
                // What was kept is of no use; the list is as if it had never been read.
            }
        }
    }

    /// <summary>The plugins of the list that the search leaves.</summary>
    public ObservableCollection<ListedPluginViewModel> Listed { get; } = [];

    public string ButtonText => IsLoaded ? "Reload" : "Load the list";

    /// <summary>Where the list is from, and how old what is shown is.</summary>
    public string Origin => _readAt is { } readAt
        ? $"from the Meerkat plugin list · updated {Ago(_now() - readAt)}"
        : "from the Meerkat plugin list · not read yet";

    public string Info { get; } =
        $"Asks {new Uri(PluginList.Url).Host} for the list of plugins when you press the button, and not before. " +
        "What was read is kept on this computer and shown again the next time. " +
        "A plugin is fetched when you press Install, from the address its entry names, and only installed if it is the file " +
        "the entry names by its SHA-256. That a plugin is listed does not say anybody reviewed it: read its source before you install it.";

    /// <summary>True while a plugin that was fetched waits for Meerkat to start again.</summary>
    public bool NeedsRestart => _cards.Any(card => card.IsStaged);

    /// <summary>What the list says about a plugin, as far as it was read; null if it is not on it.</summary>
    public PluginDescription? Find(string id) =>
        _plugins.FirstOrDefault(plugin => string.Equals(plugin.Id, id, StringComparison.OrdinalIgnoreCase));

    partial void OnQueryChanged(string value) => Filter();

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Failed = false;
        Message = "Reading the list …";
        try
        {
            var text = await _source.ReadAsync(cancellationToken);
            Show(PluginList.Parse(text), _now());
            _store?.Save(text);
            Message = _plugins.Count == 0 ? "Nothing is listed yet." : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or FormatException or OperationCanceledException)
        {
            // What was shown before stays: an old list is better than none.
            Failed = true;
            Message = exception is OperationCanceledException
                ? "The list could not be read: the website did not answer in time."
                : $"The list could not be read: {exception.Message}";
        }
    }

    private void Show(IReadOnlyList<PluginDescription> plugins, DateTimeOffset readAt)
    {
        var staged = new HashSet<string>(_installer?.Staged() ?? [], StringComparer.OrdinalIgnoreCase);
        _plugins = plugins;
        _cards = [.. plugins.Select(plugin => new ListedPluginViewModel(
            plugin,
            _installed.Contains(plugin.Id),
            _platform,
            _contracts,
            _open,
            _versionOf?.Invoke(plugin.Id),
            _installer,
            staged.Contains(plugin.Id)))];
        foreach (var card in _cards)
        {
            card.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ListedPluginViewModel.IsStaged))
                {
                    OnPropertyChanged(nameof(NeedsRestart));
                }
            };
        }

        _readAt = readAt;
        IsLoaded = true;
        OnPropertyChanged(nameof(Origin));
        OnPropertyChanged(nameof(NeedsRestart));
        Filter();
    }

    private void Filter()
    {
        Listed.Clear();
        foreach (var card in _cards.Where(card => card.Matches(Query)))
        {
            Listed.Add(card);
        }

        NothingFound = _cards.Count > 0 && Listed.Count == 0;
    }

    private static string Ago(TimeSpan age) => age switch
    {
        _ when age < TimeSpan.FromMinutes(1) => "just now",
        _ when age < TimeSpan.FromHours(1) => $"{(int)age.TotalMinutes} min ago",
        _ when age < TimeSpan.FromDays(1) => $"{(int)age.TotalHours} h ago",
        _ => $"{(int)age.TotalDays} d ago",
    };
}

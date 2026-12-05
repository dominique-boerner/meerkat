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
    private readonly Action<Uri> _open;
    private readonly string _searched;

    /// <param name="plugin">An entry of the list, which has a repository.</param>
    /// <param name="platform">The system Meerkat runs on, as the registry names it.</param>
    /// <param name="contracts">The major version of the contracts this Meerkat brings.</param>
    public ListedPluginViewModel(PluginDescription plugin, bool isInstalled, string platform, int contracts, Action<Uri> open)
    {
        _open = open;
        Name = plugin.Name;
        Initial = char.ToUpper(plugin.Name[0], CultureInfo.InvariantCulture).ToString();
        Author = $"by {plugin.Author}";
        Description = plugin.Description;
        Repository = plugin.Repository!;
        Platforms = string.Join(" · ", plugin.Platforms.Select(Title));
        IsInstalled = isInstalled;
        _searched = string.Join('\n', plugin.Name, plugin.Author, plugin.Description, plugin.Id);
        if (!plugin.Platforms.Contains(platform, StringComparer.Ordinal))
        {
            Note = $"Runs on {string.Join(" and ", plugin.Platforms.Select(Title))} only.";
        }
        else if (plugin.Contracts != contracts)
        {
            Note = $"Built for the contracts in version {plugin.Contracts}, this Meerkat brings {contracts}.";
        }
    }

    public string Name { get; }

    /// <summary>The first letter of the name, which stands where a picture would.</summary>
    public string Initial { get; }

    public string Author { get; }

    public string Description { get; }

    public Uri Repository { get; }

    /// <summary>The systems the plugin runs on, as the card names them.</summary>
    public string Platforms { get; }

    public bool IsInstalled { get; }

    /// <summary>False if the plugin is not for this system or not for the contracts of this Meerkat.</summary>
    public bool Fits => Note is null;

    /// <summary>Why the plugin does not fit; null if it does.</summary>
    public string? Note { get; }

    /// <summary>Whether every word of the search is found in the name, the author, the description or the Id.</summary>
    public bool Matches(string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => _searched.Contains(word, StringComparison.OrdinalIgnoreCase));

    [RelayCommand]
    private void Open() => _open(Repository);

    private static string Title(string platform) => platform switch
    {
        "windows" => "Windows",
        "linux" => "Linux",
        _ => platform,
    };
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
    private IReadOnlyList<PluginDescription> _plugins = [];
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
    public PluginRegistryViewModel(
        IPluginListSource source,
        IEnumerable<string> installed,
        string platform,
        int contracts,
        Action<Uri> open,
        IPluginListStore? store = null,
        Func<DateTimeOffset>? now = null)
    {
        _source = source;
        _store = store;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _installed = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
        _platform = platform;
        _contracts = contracts;
        _open = open;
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
        "The list names plugins and links to their source; Meerkat installs nothing from it. " +
        "That a plugin is listed does not say anybody reviewed it: read its source before you install it.";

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
        _plugins = plugins;
        _readAt = readAt;
        IsLoaded = true;
        OnPropertyChanged(nameof(Origin));
        Filter();
    }

    private void Filter()
    {
        Listed.Clear();
        foreach (var plugin in _plugins.Select(plugin => new ListedPluginViewModel(plugin, _installed.Contains(plugin.Id), _platform, _contracts, _open)))
        {
            if (plugin.Matches(Query))
            {
                Listed.Add(plugin);
            }
        }

        NothingFound = _plugins.Count > 0 && Listed.Count == 0;
    }

    private static string Ago(TimeSpan age) => age switch
    {
        _ when age < TimeSpan.FromMinutes(1) => "just now",
        _ when age < TimeSpan.FromHours(1) => $"{(int)age.TotalMinutes} min ago",
        _ when age < TimeSpan.FromDays(1) => $"{(int)age.TotalHours} h ago",
        _ => $"{(int)age.TotalDays} d ago",
    };
}

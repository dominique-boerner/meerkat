using System.Collections.ObjectModel;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Plugins;

namespace Meerkat.App.SettingsUi;

/// <summary>A plugin of the registry as the settings list it, with what stands against using it here.</summary>
public sealed partial class ListedPluginViewModel : ObservableObject
{
    private readonly Action<Uri> _open;
    private readonly string _searched;

    /// <summary>False while the search asks for something this plugin is not.</summary>
    [ObservableProperty]
    private bool _isShown = true;

    /// <param name="platform">The system Meerkat runs on, as the registry names it.</param>
    /// <param name="contracts">The major version of the contracts this Meerkat brings.</param>
    public ListedPluginViewModel(ListedPlugin plugin, bool isInstalled, string platform, int contracts, Action<Uri> open)
    {
        _open = open;
        Name = plugin.Name;
        Author = $"by {plugin.Author}";
        Description = plugin.Description;
        Repository = plugin.Repository;
        Platforms = string.Join(" · ", plugin.Platforms.Select(Title));
        _searched = string.Join('\n', plugin.Name, plugin.Author, plugin.Description, plugin.Id);
        if (!plugin.Platforms.Contains(platform, StringComparer.Ordinal))
        {
            Note = $"Runs on {string.Join(" and ", plugin.Platforms.Select(Title))} only.";
        }
        else if (plugin.Contracts != contracts)
        {
            Note = $"Built for the contracts in version {plugin.Contracts}, this Meerkat brings {contracts}.";
        }

        Fits = Note is null;
        if (isInstalled)
        {
            Note = Note is null ? "Installed." : $"Installed. {Note}";
        }
    }

    public string Name { get; }

    public string Author { get; }

    public string Description { get; }

    public Uri Repository { get; }

    /// <summary>The systems the plugin runs on, as the card names them.</summary>
    public string Platforms { get; }

    /// <summary>False if the plugin is not for this system or not for the contracts of this Meerkat.</summary>
    public bool Fits { get; }

    /// <summary>That it is installed, or why it does not fit; null if there is nothing to say.</summary>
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
/// The plugins others built, from the registry of Meerkat. The list is asked for when the user wants
/// to see it and not before: Meerkat contacts nobody on its own for it.
/// </summary>
public sealed partial class PluginRegistryViewModel : ObservableObject
{
    private readonly IPluginListSource _source;
    private readonly IReadOnlySet<string> _installed;
    private readonly string _platform;
    private readonly int _contracts;
    private readonly Action<Uri> _open;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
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
    public PluginRegistryViewModel(IPluginListSource source, IEnumerable<string> installed, string platform, int contracts, Action<Uri> open)
    {
        _source = source;
        _installed = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
        _platform = platform;
        _contracts = contracts;
        _open = open;
    }

    public ObservableCollection<ListedPluginViewModel> Listed { get; } = [];

    public string ButtonText => IsLoaded ? "Read the list again" : "Show what others built";

    partial void OnQueryChanged(string value) => Filter();

    private void Filter()
    {
        foreach (var plugin in Listed)
        {
            plugin.IsShown = plugin.Matches(Query);
        }

        NothingFound = Listed.Count > 0 && !Listed.Any(plugin => plugin.IsShown);
    }

    public string Info { get; } =
        $"Asks {new Uri(PluginList.Url).Host} for the list of plugins when you press this, and not before. " +
        "The list names plugins and links to their source; Meerkat installs nothing from it. " +
        "That a plugin is listed does not say anybody reviewed it: read its source before you install it.";

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Failed = false;
        Message = "Reading the list …";
        try
        {
            var plugins = PluginList.Parse(await _source.ReadAsync(cancellationToken));
            Listed.Clear();
            foreach (var plugin in plugins)
            {
                Listed.Add(new ListedPluginViewModel(plugin, _installed.Contains(plugin.Id), _platform, _contracts, _open));
            }

            Filter();
            IsLoaded = true;
            Message = plugins.Count == 0 ? "Nothing is listed yet." : null;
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
}

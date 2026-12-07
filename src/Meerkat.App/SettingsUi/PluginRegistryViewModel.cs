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
    /// <param name="source">The list the entry is from, where more than one is read; null where that says nothing.</param>
    public ListedPluginViewModel(
        PluginDescription plugin,
        bool isInstalled,
        string platform,
        int contracts,
        Action<Uri> open,
        string? installedVersion = null,
        PluginInstaller? installer = null,
        bool isStaged = false,
        string? source = null)
    {
        _plugin = plugin;
        _installer = installer;
        _open = open;
        _isStaged = isStaged;
        Name = plugin.Name;
        Initial = char.ToUpper(plugin.Name[0], CultureInfo.InvariantCulture).ToString();
        Author = $"by {plugin.Author}";
        Byline = source is null ? Author : $"{Author} · from {source}";
        Description = plugin.Description;
        Repository = plugin.Repository!;
        Version = plugin.Version;
        Platforms = string.Join(" · ", plugin.Platforms.Select(Title));
        IsInstalled = isInstalled;
        IsNewer = isInstalled && Number(plugin.Version) is { } offered && Number(installedVersion) is { } installed && offered > installed;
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

    public string Id => _plugin.Id;

    public string Name { get; }

    /// <summary>The first letter of the name, which stands where a picture would.</summary>
    public string Initial { get; }

    public string Author { get; }

    /// <summary>The author, and the list the entry is from where more than one is read.</summary>
    public string Byline { get; }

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
    public bool Fits => Note is null;

    /// <summary>Why the plugin does not fit; null if it does.</summary>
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

/// <summary>A list of plugins as the settings name it: the one of Meerkat, or one a team added.</summary>
public sealed partial class PluginListViewModel : ObservableObject
{
    private readonly Action<PluginListViewModel> _remove;
    private readonly Action _use;

    /// <summary>False if the list is left out for now: it is not asked and its plugins are not shown.</summary>
    [ObservableProperty]
    private bool _isUsed;

    /// <summary>Where the list lies and, once it was read, how many plugins it names.</summary>
    [ObservableProperty]
    private string _detail = string.Empty;

    /// <summary>How old what is shown of the list is, or that it was not read.</summary>
    [ObservableProperty]
    private string _state = string.Empty;

    /// <summary>True if the list could not be read the last time it was asked for.</summary>
    [ObservableProperty]
    private bool _failed;

    /// <summary>True for a list that was added just now, which is marked for a moment.</summary>
    [ObservableProperty]
    private bool _isNew;

    public PluginListViewModel(Uri address, bool isUsed, Action use, Action<PluginListViewModel> remove)
    {
        Address = address;
        _isUsed = isUsed;
        _use = use;
        _remove = remove;
    }

    public Uri Address { get; }

    public bool IsPublic => Address == PluginList.Address;

    /// <summary>False for the list of Meerkat, which is switched off but not removed.</summary>
    public bool CanRemove => !IsPublic;

    /// <summary>What the list is called, in its row and on the cards of its plugins.</summary>
    public string Name => IsPublic ? "Meerkat plugin list" : Address.Host;

    /// <summary>The address without what every one of them starts with.</summary>
    public string Place => Address.Host + Address.AbsolutePath;

    partial void OnIsUsedChanged(bool value) => _use();

    [RelayCommand]
    private void Remove() => _remove(this);
}

/// <summary>
/// The plugins others built, from the registry of Meerkat and from the lists a team added for
/// plugins of its own. A website is asked for its list when the user wants it and not before:
/// Meerkat contacts nobody on its own for it. What was read is kept, so that it is there the next
/// time without asking again.
/// </summary>
public sealed partial class PluginRegistryViewModel : ObservableObject
{
    /// <summary>How long nothing has to be typed before the address is asked for a list.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(600);

    private readonly IPluginListSource _source;
    private readonly IPluginListStore? _store;
    private readonly Func<DateTimeOffset> _now;
    private readonly IReadOnlySet<string> _installed;
    private readonly string _platform;
    private readonly int _contracts;
    private readonly Action<Uri> _open;
    private readonly Func<string, string?>? _versionOf;
    private readonly PluginInstaller? _installer;
    private readonly Action<PluginListChoice>? _choose;
    private readonly Func<TimeSpan, CancellationToken, Task> _wait;
    private readonly Dictionary<Uri, (IReadOnlyList<PluginDescription> Plugins, DateTimeOffset ReadAt)> _read = [];
    private PluginListChoice _choice;
    private IReadOnlyList<PluginDescription> _plugins = [];
    private List<ListedPluginViewModel> _cards = [];
    private DateTimeOffset? _readAt;
    private CancellationTokenSource? _checking;
    private (Uri Address, string Text, IReadOnlyList<PluginDescription> Plugins)? _found;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(Origin), nameof(Age))]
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

    /// <summary>True while the lists are shown, below what says where the plugins are from.</summary>
    [ObservableProperty]
    private bool _showsLists;

    /// <summary>True while there is a field for the address of a list to add.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTrustNote))]
    private bool _isAdding;

    /// <summary>The address of a list the user is about to add.</summary>
    [ObservableProperty]
    private string _newList = string.Empty;

    /// <summary>True while the address that was typed is asked for a list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTrustNote))]
    private bool _isChecking;

    /// <summary>What the list at the address is called; null until one was found there.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAdd), nameof(ShowsTrustNote))]
    [NotifyCanExecuteChangedFor(nameof(AddListCommand))]
    private string? _foundName;

    /// <summary>What follows the name of the list that was found: how many plugins it names.</summary>
    [ObservableProperty]
    private string? _foundDetail;

    /// <summary>Why what was typed is not added as a list; null if nothing stands against it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTrustNote))]
    private string? _listError;

    /// <param name="installed">The names of the plugins that are installed.</param>
    /// <param name="open">Opens the repository of a plugin in the browser.</param>
    /// <param name="store">Keeps the lists between two times they are asked for; null keeps nothing.</param>
    /// <param name="now">Tells the time, in place of the clock; left out everywhere but in tests.</param>
    /// <param name="versionOf">Tells the version of a plugin that is installed, as far as it is known.</param>
    /// <param name="installer">Fetches a plugin when the user asks for it; null where the list only links.</param>
    /// <param name="choice">The lists that are read; left out, it is the one of Meerkat.</param>
    /// <param name="choose">Stores which lists are read, when the user changes them.</param>
    /// <param name="wait">Waits, in place of the clock; left out everywhere but in tests.</param>
    public PluginRegistryViewModel(
        IPluginListSource source,
        IEnumerable<string> installed,
        string platform,
        int contracts,
        Action<Uri> open,
        IPluginListStore? store = null,
        Func<DateTimeOffset>? now = null,
        Func<string, string?>? versionOf = null,
        PluginInstaller? installer = null,
        PluginListChoice? choice = null,
        Action<PluginListChoice>? choose = null,
        Func<TimeSpan, CancellationToken, Task>? wait = null)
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
        _choice = choice ?? PluginListChoice.Default;
        _choose = choose;
        _wait = wait ?? Task.Delay;

        var used = _choice.Addresses();
        Lists.Add(new PluginListViewModel(PluginList.Address, _choice.UsePublic, Choose, Remove));
        foreach (var address in _choice.Added())
        {
            Lists.Add(new PluginListViewModel(address, used.Contains(address), Choose, Remove));
        }

        foreach (var address in used)
        {
            Recall(address);
        }

        Show();
    }

    /// <summary>The plugins of the lists that the search leaves.</summary>
    public ObservableCollection<ListedPluginViewModel> Listed { get; } = [];

    /// <summary>The list of Meerkat, then the ones that were added.</summary>
    public ObservableCollection<PluginListViewModel> Lists { get; } = [];

    public string ButtonText => IsLoaded ? "Reload" : _choice.Addresses().Count > 1 ? "Load the lists" : "Load the list";

    /// <summary>Which lists the plugins are from. It is what opens the lists.</summary>
    public string From => Lists.Where(list => list.IsUsed).ToList() switch
    {
        [] => "from no list",
        [var only] => $"from {only.Name}",
        var lists => $"from {lists.Count} lists",
    };

    /// <summary>How old what is shown is; null while no list is read.</summary>
    public string? Age => _choice.Addresses().Count == 0
        ? null
        : _readAt is { } readAt ? $"updated {Ago(_now() - readAt)}" : "not read yet";

    /// <summary>Where the plugins are from, and how old what is shown is.</summary>
    public string Origin => Age is null ? From : $"{From} · {Age}";

    public string Info
    {
        get
        {
            var hosts = _choice.Addresses().Select(address => address.Host).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var asks = hosts switch
            {
                [] => "Asks nobody for a list of plugins while none is read. ",
                [var host] => $"Asks {host} for the list of plugins when you press the button, and not before. ",
                _ => $"Asks {string.Join(", ", hosts.SkipLast(1))} and {hosts[^1]} for their lists of plugins when you press the button, and not before. ",
            };
            return asks +
                "An address you type to add a list is asked for it once you stop typing. " +
                "What was read is kept on this computer and shown again the next time. " +
                "A plugin is fetched when you press Install, from the address its entry names, and only installed if it is the file " +
                "the entry names by its SHA-256. That a plugin is listed does not say anybody reviewed it: read its source before you install it.";
        }
    }

    /// <summary>True while a plugin that was fetched waits for Meerkat to start again.</summary>
    public bool NeedsRestart => _cards.Any(card => card.IsStaged);

    /// <summary>True once a list was found at the address that was typed, and not before.</summary>
    public bool CanAdd => FoundName is not null;

    /// <summary>True while nothing is said about the address, so there is room to say what adding a list means.</summary>
    public bool ShowsTrustNote => IsAdding && !IsChecking && FoundName is null && ListError is null;

    /// <summary>Done once the address that was typed last was looked at. Tests wait for it.</summary>
    public Task Checked { get; private set; } = Task.CompletedTask;

    /// <summary>What the lists say about a plugin, as far as they were read; null if it is on none.</summary>
    public PluginDescription? Find(string id) =>
        _plugins.FirstOrDefault(plugin => string.Equals(plugin.Id, id, StringComparison.OrdinalIgnoreCase));

    partial void OnQueryChanged(string value) => Filter();

    partial void OnNewListChanged(string value)
    {
        _checking?.Cancel();
        _checking = new CancellationTokenSource();
        _found = null;
        FoundName = null;
        FoundDetail = null;
        ListError = null;
        IsChecking = false;
        Checked = string.IsNullOrWhiteSpace(value) ? Task.CompletedTask : CheckAsync(value, _checking.Token);
    }

    // The field goes with the lists: opened again, they show what is there and nothing half typed.
    partial void OnShowsListsChanged(bool value)
    {
        if (!value)
        {
            CancelAdd();
        }
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var addresses = _choice.Addresses();
        Failed = false;
        if (addresses.Count == 0)
        {
            Message = "No list is read. Switch one on or add one of your own.";
            return;
        }

        Message = addresses.Count > 1 ? "Reading the lists …" : "Reading the list …";
        var problems = new List<string>();
        foreach (var address in addresses)
        {
            var list = Lists.First(known => known.Address == address);
            try
            {
                var text = await _source.ReadAsync(address, cancellationToken);
                _read[address] = (PluginList.Parse(text), _now());
                _store?.Save(address, text);
                list.Failed = false;
            }
            catch (Exception exception) when (exception is HttpRequestException or FormatException or OperationCanceledException)
            {
                // What was shown of it before stays: an old list is better than none.
                list.Failed = true;
                var why = exception is OperationCanceledException ? "the website did not answer in time." : exception.Message;
                problems.Add(addresses.Count > 1
                    ? $"The list of {list.Name} could not be read: {why}"
                    : $"The list could not be read: {why}");
            }
        }

        Show();
        Failed = problems.Count > 0;
        Message = problems.Count > 0 ? string.Join(' ', problems) : _plugins.Count == 0 ? "Nothing is listed yet." : null;
    }

    /// <summary>Shows the field for the address of a list. Most never need it, so it is not there before.</summary>
    [RelayCommand]
    private void StartAdd() => IsAdding = true;

    [RelayCommand]
    private void CancelAdd()
    {
        IsAdding = false;
        NewList = string.Empty;
    }

    /// <summary>
    /// Adds the list that was found at the address. It was read to find it, so its plugins are there at once.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void AddList()
    {
        if (_found is not { } found)
        {
            return;
        }

        foreach (var known in Lists)
        {
            known.IsNew = false;
        }

        _read[found.Address] = (found.Plugins, _now());
        _store?.Save(found.Address, found.Text);
        Lists.Add(new PluginListViewModel(found.Address, true, Choose, Remove) { IsNew = true });
        CancelAdd();
        Choose();
    }

    /// <summary>
    /// Looks at what was typed once nothing more is typed for a moment, and asks the address for its
    /// list. Typing on takes the question back.
    /// </summary>
    private async Task CheckAsync(string typed, CancellationToken cancellationToken)
    {
        try
        {
            await _wait(Pause, cancellationToken);
            if (!PluginList.TryAddress(typed, out var address))
            {
                ListError = "The address of a list starts with https://.";
                return;
            }

            if (Lists.Any(list => list.Address == address))
            {
                ListError = "This list is there already.";
                return;
            }

            IsChecking = true;
            var text = await _source.ReadAsync(address, cancellationToken);
            var plugins = PluginList.Parse(text);
            cancellationToken.ThrowIfCancellationRequested();
            _found = (address, text, plugins);
            FoundDetail = Count(plugins.Count);
            FoundName = address.Host;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Something else was typed, or the field is gone.
            return;
        }
        catch (Exception exception) when (exception is HttpRequestException or FormatException or OperationCanceledException)
        {
            ListError = "No plugin list at this address · " + exception switch
            {
                HttpRequestException { StatusCode: { } status } => $"the server answered {(int)status} {new HttpResponseMessage(status).ReasonPhrase}".TrimEnd(),
                FormatException => "what is there is not a list of plugins",
                OperationCanceledException => "the server did not answer in time",
                _ => exception.Message,
            };
        }

        IsChecking = false;
    }

    private void Remove(PluginListViewModel list)
    {
        if (!list.CanRemove || !Lists.Remove(list))
        {
            return;
        }

        _read.Remove(list.Address);
        _store?.Forget(list.Address);
        Choose();
    }

    // The rows are what the user sees, so what is read and what is stored follows from them.
    private void Choose()
    {
        var added = Lists.Where(list => !list.IsPublic).ToList();
        _choice = new PluginListChoice(
            Lists.First(list => list.IsPublic).IsUsed,
            [.. added.Select(list => list.Address.AbsoluteUri)],
            [.. added.Where(list => !list.IsUsed).Select(list => list.Address.AbsoluteUri)]);
        _choose?.Invoke(_choice);
        foreach (var address in _choice.Addresses())
        {
            Recall(address);
        }

        Failed = false;
        Message = null;
        Show();
    }

    private void Recall(Uri address)
    {
        if (_read.ContainsKey(address) || _store?.Load(address) is not { } kept)
        {
            return;
        }

        try
        {
            _read[address] = (PluginList.Parse(kept.Text), kept.ReadAt);
        }
        catch (FormatException)
        {
            // What was kept is of no use; the list is as if it had never been read.
        }
    }

    /// <summary>
    /// Puts together what was read of the lists. A plugin that two lists name is taken from the first
    /// of them, and the list of Meerkat is the first: a list that was added does not replace what the
    /// registry of Meerkat offers under the same Id.
    /// </summary>
    private void Show()
    {
        var staged = new HashSet<string>(_installer?.Staged() ?? [], StringComparer.OrdinalIgnoreCase);
        var several = Lists.Count(list => list.IsUsed) > 1;
        var plugins = new List<PluginDescription>();
        var cards = new List<ListedPluginViewModel>();
        DateTimeOffset? oldest = null;
        foreach (var list in Lists)
        {
            var read = _read.TryGetValue(list.Address, out var known) ? known : ((IReadOnlyList<PluginDescription> Plugins, DateTimeOffset ReadAt)?)null;
            list.Detail = read is { } counted ? $"{list.Place} · {Count(counted.Plugins.Count)}" : list.Place;
            list.State = !list.IsUsed ? "switched off" : read is { } shown ? Ago(_now() - shown.ReadAt) : "not read yet";
            if (!list.IsUsed || read is not { } listed)
            {
                continue;
            }

            oldest = oldest is { } before && before < listed.ReadAt ? before : listed.ReadAt;
            foreach (var plugin in listed.Plugins.Where(plugin => !plugins.Any(taken => string.Equals(taken.Id, plugin.Id, StringComparison.OrdinalIgnoreCase))))
            {
                plugins.Add(plugin);
                cards.Add(new ListedPluginViewModel(
                    plugin,
                    _installed.Contains(plugin.Id),
                    _platform,
                    _contracts,
                    _open,
                    _versionOf?.Invoke(plugin.Id),
                    _installer,
                    staged.Contains(plugin.Id),
                    several ? list.Name : null));
            }
        }

        _plugins = plugins;
        _cards = cards;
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

        _readAt = oldest;
        IsLoaded = oldest is not null;
        OnPropertyChanged(nameof(From));
        OnPropertyChanged(nameof(Age));
        OnPropertyChanged(nameof(Origin));
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(Info));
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

    private static string Count(int plugins) => plugins == 1 ? "1 plugin" : $"{plugins} plugins";

    private static string Ago(TimeSpan age) => age switch
    {
        _ when age < TimeSpan.FromMinutes(1) => "just now",
        _ when age < TimeSpan.FromHours(1) => $"{(int)age.TotalMinutes} min ago",
        _ when age < TimeSpan.FromDays(1) => $"{(int)age.TotalHours} h ago",
        _ => $"{(int)age.TotalDays} d ago",
    };
}

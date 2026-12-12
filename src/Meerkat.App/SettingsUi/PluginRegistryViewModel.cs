using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions.Accounts;
using Meerkat.App.Plugins;

namespace Meerkat.App.SettingsUi;

/// <summary>A plugin of the registry as the settings show it, with what stands against using it here.</summary>
public sealed partial class ListedPluginViewModel : ObservableObject
{
    private readonly PluginDescription _plugin;
    private readonly Uri? _list;
    private readonly PluginInstaller? _installer;
    private readonly Action<Uri> _open;
    private readonly string _searched;
    private readonly bool _isHeld;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    private bool _isInstalling;

    /// <summary>True once the plugin was fetched: it moves in when Meerkat starts the next time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall), nameof(Waiting), nameof(HeldNote))]
    private bool _isStaged;

    /// <summary>Why it could not be installed; null if nothing went wrong.</summary>
    [ObservableProperty]
    private string? _error;

    /// <summary>
    /// What Meerkat asks before it puts the plugin in place, once it was fetched and looked into; null
    /// while nothing is asked.
    /// </summary>
    [ObservableProperty]
    private PluginQuestionViewModel? _question;

    /// <param name="plugin">An entry of the list, which has a repository.</param>
    /// <param name="installedVersion">The version that is installed, as far as it is known.</param>
    /// <param name="platform">The system Meerkat runs on, as the registry names it.</param>
    /// <param name="contracts">The major version of the contracts this Meerkat brings.</param>
    /// <param name="installer">Fetches the plugin; null where nothing is installed from the list.</param>
    /// <param name="source">The list the entry is from, where more than one is read; null where that says nothing.</param>
    /// <param name="list">The address of that list, whose access token signs in where the plugin is fetched from its host.</param>
    /// <param name="isHeld">True if Meerkat looked into this version by itself and did not put it in place, because it can do more.</param>
    public ListedPluginViewModel(
        PluginDescription plugin,
        bool isInstalled,
        string platform,
        int contracts,
        Action<Uri> open,
        string? installedVersion = null,
        PluginInstaller? installer = null,
        bool isStaged = false,
        string? source = null,
        Uri? list = null,
        bool isHeld = false)
    {
        _plugin = plugin;
        _list = list;
        _isHeld = isHeld;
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
        IsNewer = isInstalled && plugin.IsLaterThan(installedVersion);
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
        && !IsInstalling && !IsStaged;

    public string InstallText => IsNewer ? "Update" : "Install";

    /// <summary>
    /// Said at the button: where the plugin is fetched from, that Meerkat looks into it and asks
    /// before anything is put in place, and that it can still be taken back after that.
    /// </summary>
    public string InstallTip =>
        $"Fetches {Name}{(Version is null ? null : " " + Version)} from {_plugin.Download?.Url.Host} and looks into its code. " +
        "Meerkat says what it found and asks before it puts the plugin in place. It moves in when Meerkat restarts; until then you can undo it.";

    public string Waiting => IsNewer ? "Is updated when Meerkat restarts." : "Is installed when Meerkat restarts.";

    /// <summary>
    /// Why a later version is not there although the plugins are kept up to date; null where nothing
    /// was held back. Meerkat fetches by itself only what can do no more than the version that is
    /// installed, so this one waits for the user, and <i>Update</i> asks about it.
    /// </summary>
    public string? HeldNote => _isHeld && IsNewer && !IsStaged
        ? $"Meerkat did not install {(Version is null ? "the later version" : "version " + Version)} by itself: it can do more than the one you have, or that could not be told. Update says what was found, and asks."
        : null;

    /// <summary>Whether every word of the search is found in the name, the author, the description or the Id.</summary>
    public bool Matches(string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => _searched.Contains(word, StringComparison.OrdinalIgnoreCase));

    [RelayCommand]
    private void Open() => _open(Repository);

    [RelayCommand]
    private async Task InstallAsync(CancellationToken cancellationToken)
    {
        Error = null;
        if (_installer is null || !CanInstall)
        {
            return;
        }

        IsInstalling = true;
        try
        {
            // Fetched and looked into, and nothing of it is put in place before the user said so.
            var fetched = await _installer.FetchAsync(_plugin, _list, cancellationToken);
            var question = new PluginQuestionViewModel(
                Name,
                Version,
                Author,
                Repository.ToString(),
                fetched.Found,
                IsNewer ? _installer.InstalledFindings(_plugin.Id) : null,
                () => _open(Repository),
                fetched.Plugin.Capabilities);
            if (question.IsNeeded)
            {
                Question = question;
                try
                {
                    if (!await question.Answer.WaitAsync(cancellationToken))
                    {
                        return;
                    }
                }
                finally
                {
                    Question = null;
                }
            }

            _installer.Stage(fetched);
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
}

/// <summary>A list of plugins as the settings name it: the one of Meerkat, or one a team added.</summary>
public sealed partial class PluginListViewModel : ObservableObject
{
    private readonly Action<PluginListViewModel> _remove;
    private readonly Action _use;
    private readonly PluginListTokens? _tokens;
    private readonly Action? _signedIn;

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

    /// <summary>True if the list is read with the access token of an account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccountText), nameof(AccountHint), nameof(KeepUpToDateHint))]
    private bool _hasToken;

    /// <summary>True while the row has a field to choose the account the list signs in with.</summary>
    [ObservableProperty]
    private bool _isChoosingAccount;

    /// <summary>
    /// True if the plugins that were installed from this list are kept up to date. It is said for each
    /// list that was added, and counts while keeping plugins up to date is switched on at all.
    /// </summary>
    [ObservableProperty]
    private bool _keepsUpToDate;

    /// <summary>
    /// True while the row offers <see cref="KeepsUpToDate"/>: for a list that was added and is read,
    /// while plugins are kept up to date. The list of Meerkat takes part without being asked for it.
    /// </summary>
    [ObservableProperty]
    private bool _canKeepUpToDate;

    /// <param name="tokens">Knows which account the list signs in with; null where a list is not signed in to.</param>
    /// <param name="signedIn">Told that the list is read with a token now or without one, and that the field for it came or went.</param>
    /// <param name="keepsUpToDate">True if the plugins that were installed from the list are kept up to date.</param>
    public PluginListViewModel(
        Uri address,
        bool isUsed,
        Action use,
        Action<PluginListViewModel> remove,
        PluginListTokens? tokens = null,
        Action? signedIn = null,
        bool keepsUpToDate = false)
    {
        Address = address;
        _isUsed = isUsed;
        _keepsUpToDate = keepsUpToDate;
        _use = use;
        _remove = remove;
        _tokens = tokens;
        _signedIn = signedIn;
        _hasToken = !IsPublic && tokens?.Of(address) is not null;
    }

    /// <summary>Looks again whether the list has a token: its account may have been removed, or its token renewed.</summary>
    public void Follow()
    {
        HasToken = !IsPublic && _tokens?.Of(Address) is not null;
        OnPropertyChanged(nameof(AccountId));
    }

    public Uri Address { get; }

    public bool IsPublic => Address == PluginList.Address;

    /// <summary>False for the list of Meerkat, which everybody reads without signing in, and where there are no accounts.</summary>
    public bool CanSignIn => !IsPublic && _tokens?.Accounts is not null;

    /// <summary>The accounts the field offers.</summary>
    public IMeerkatAccounts? Accounts => _tokens?.Accounts;

    /// <summary>
    /// The account the list signs in with; null if it is read without a token. The token is entered once,
    /// on the page Accounts, and the list only says which one it uses.
    /// </summary>
    public string? AccountId
    {
        get => _tokens?.AccountOf(Address);
        set
        {
            if (_tokens is null || !CanSignIn || value == AccountId)
            {
                return;
            }

            _tokens.Choose(Address, value);
            OnPropertyChanged();
            HasToken = value is not null;
            if (value is not null)
            {
                IsChoosingAccount = false;
            }
        }
    }

    /// <summary>What opens the field for the account.</summary>
    public string AccountText => HasToken ? "Change account" : "Choose account";

    public string AccountHint => HasToken
        ? $"The token of this account is sent to {Address.Host} only. It is renewed on the page Accounts."
        : $"For a list that needs a sign-in. The token of the account is sent to {Address.Host} only.";

    /// <summary>What keeping the plugins of this list up to date means, which is more than for the list of Meerkat.</summary>
    public string KeepUpToDateHint =>
        $"Meerkat asks {Address.Host} for this list when it starts and once a day, as long as a plugin from it is installed" +
        $"{(HasToken ? ", and sends the access token of its account for that" : null)}. " +
        "A later version that can do no more than the one you have is fetched and moves in when Meerkat restarts, without anybody looking at it. " +
        "Nobody at Meerkat reviews what this list offers: switch it on for a list you trust as you trust the plugins on it.";

    /// <summary>False for the list of Meerkat, which is switched off but not removed.</summary>
    public bool CanRemove => !IsPublic;

    /// <summary>What the list is called, in its row and on the cards of its plugins.</summary>
    public string Name => IsPublic ? "Meerkat plugin list" : Address.Host;

    /// <summary>The address without what every one of them starts with.</summary>
    public string Place => Address.Host + Address.AbsolutePath;

    partial void OnIsUsedChanged(bool value) => _use();

    partial void OnKeepsUpToDateChanged(bool value) => _use();

    partial void OnHasTokenChanged(bool value) => _signedIn?.Invoke();

    partial void OnIsChoosingAccountChanged(bool value) => _signedIn?.Invoke();

    [RelayCommand]
    private void Remove() => _remove(this);

    [RelayCommand]
    private void ChooseAccount()
    {
        // What the row says follows the accounts as they are now: one that was removed meanwhile signs in nowhere.
        HasToken = AccountId is not null;
        OnPropertyChanged(nameof(AccountId));
        IsChoosingAccount = CanSignIn;
    }

    [RelayCommand]
    private void CloseAccount() => IsChoosingAccount = false;

    /// <summary>Reads the list without a token from now on. The account stays on the page Accounts.</summary>
    [RelayCommand]
    private void SignOut()
    {
        AccountId = null;
        IsChoosingAccount = false;
    }
}

/// <summary>
/// The plugins others built, from the registry of Meerkat and from the lists a team added for
/// plugins of its own. A website is asked for its list when the user wants it and not before:
/// Meerkat contacts nobody on its own for it, unless the user switched on that plugins are kept up
/// to date, which is said here and is off until then. What was read is kept, so that it is there
/// the next time without asking again.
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
    private readonly PluginListTokens? _tokens;
    private readonly Func<PluginDescription, bool>? _isHeld;
    private readonly Dictionary<Uri, (IReadOnlyList<PluginDescription> Plugins, DateTimeOffset ReadAt)> _read = [];
    private PluginListChoice _choice;
    private IReadOnlyList<PluginDescription> _plugins = [];
    private List<ListedPluginViewModel> _cards = [];
    private DateTimeOffset? _readAt;
    private CancellationTokenSource? _checking;
    private (Uri Address, string Text, IReadOnlyList<PluginDescription> Plugins, string? AccountId)? _found;
    private bool _clearingAccount;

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
    [NotifyPropertyChangedFor(nameof(ShowsTrustNote), nameof(KeepsListsOpen))]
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

    /// <summary>
    /// True once the address that was typed answered as one does that wants a sign-in first: there
    /// is a field to choose an account then, and not before.
    /// </summary>
    [ObservableProperty]
    private bool _asksForAccount;

    /// <summary>The account whose token signs in at the list the user is about to add.</summary>
    [ObservableProperty]
    private string? _newAccountId;

    /// <summary>
    /// True if Meerkat reads the lists by itself, when it starts and once a day, and fetches a later
    /// version of a plugin that was installed from one. Off until the user switches it on.
    /// </summary>
    [ObservableProperty]
    private bool _keepsUpToDate;

    /// <param name="installed">The names of the plugins that are installed.</param>
    /// <param name="open">Opens the repository of a plugin in the browser.</param>
    /// <param name="store">Keeps the lists between two times they are asked for; null keeps nothing.</param>
    /// <param name="now">Tells the time, in place of the clock; left out everywhere but in tests.</param>
    /// <param name="versionOf">Tells the version of a plugin that is installed, as far as it is known.</param>
    /// <param name="installer">Fetches a plugin when the user asks for it; null where the list only links.</param>
    /// <param name="choice">The lists that are read; left out, it is the one of Meerkat.</param>
    /// <param name="choose">Stores which lists are read, when the user changes them.</param>
    /// <param name="wait">Waits, in place of the clock; left out everywhere but in tests.</param>
    /// <param name="tokens">Knows which account a list that needs a sign-in uses; null where no list is signed in to.</param>
    /// <param name="isHeld">Tells whether Meerkat looked into the version an entry offers and did not put it in place by itself.</param>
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
        Func<TimeSpan, CancellationToken, Task>? wait = null,
        PluginListTokens? tokens = null,
        Func<PluginDescription, bool>? isHeld = null)
    {
        _source = source;
        _tokens = tokens;
        _isHeld = isHeld;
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
        _keepsUpToDate = _choice.KeepUpToDate;

        var used = _choice.Addresses();
        var kept = _choice.KeptUpToDate.Select(text => PluginList.TryAddress(text, out var named) ? named : null).ToList();
        Lists.Add(new PluginListViewModel(PluginList.Address, _choice.UsePublic, Choose, Remove));
        foreach (var address in _choice.Added())
        {
            Lists.Add(Added(address, used.Contains(address), kept.Contains(address)));
        }

        Offer();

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
            var itself = _choice.ReadByItself().Select(address => address.Host).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var asks = hosts switch
            {
                [] => "Asks nobody for a list of plugins while none is read. ",
                _ when itself.Count > 0 => AsksByItself(itself, [.. hosts.Except(itself, StringComparer.OrdinalIgnoreCase)]),
                [var host] => $"Asks {host} for the list of plugins when you press the button, and not before. ",
                _ => $"Asks {Named(hosts)} for their lists of plugins when you press the button, and not before. ",
            };
            var signsIn = Lists.Any(list => list.HasToken)
                ? "A list that signs in sends the access token of its account to the host of that list only, to read it and to fetch its plugins from there. "
                : string.Empty;
            return asks +
                "An address you type to add a list is asked for it once you stop typing. " +
                "What was read is kept on this computer and shown again the next time. " +
                signsIn +
                "A plugin is fetched when you press Install, from the address its entry names, and only installed if it is the file " +
                "the entry names by its SHA-256. That a plugin is listed does not say anybody reviewed it: read its source before you install it.";
        }
    }

    // What is said once plugins are kept up to date: who is asked without a click, what comes of it, and who still is not.
    private static string AsksByItself(IReadOnlyList<string> itself, IReadOnlyList<string> others) =>
        $"Asks {Named(itself)} for {(itself.Count == 1 ? "its list" : "their lists")} of plugins when Meerkat starts and once a day, " +
        $"as long as a plugin is installed from {(itself.Count == 1 ? "it" : "them")}, and when you press the button. " +
        "A later version of such a plugin that can do no more than the one you have is fetched and moves in when Meerkat restarts; " +
        "one that can do more waits until you press Update. " +
        (others.Count == 0 ? string.Empty : $"Asks {Named(others)} when you press the button, and not before. ");

    private static string Named(IReadOnlyList<string> hosts) =>
        hosts.Count == 1 ? hosts[0] : $"{string.Join(", ", hosts.SkipLast(1))} and {hosts[^1]}";

    /// <summary>
    /// What the switch for keeping plugins up to date does, and what Meerkat does without it. That a
    /// list of one's own is asked for separately is only said where there is one.
    /// </summary>
    public string KeepsUpToDateInfo =>
        "Off: Meerkat asks no list of plugins unless you press a button. " +
        "On: it asks when it starts and once a day, and fetches a later version of a plugin you installed from a list if that version can do no more than the one you have. " +
        "It moves in when Meerkat restarts." +
        (Lists.Any(list => !list.IsPublic) ? " A list you added takes part only where you say so at the list." : string.Empty);

    /// <summary>True while a plugin that was fetched waits for Meerkat to start again.</summary>
    public bool NeedsRestart => _cards.Any(card => card.IsStaged);

    /// <summary>What is asked about a plugin that was fetched, before it is put in place; null while nothing is asked.</summary>
    public PluginQuestionViewModel? Question => _cards.Select(card => card.Question).FirstOrDefault(question => question is not null);

    /// <summary>True once a list was found at the address that was typed, and not before.</summary>
    public bool CanAdd => FoundName is not null;

    /// <summary>True while nothing is said about the address, so there is room to say what adding a list means.</summary>
    public bool ShowsTrustNote => IsAdding && !IsChecking && FoundName is null && ListError is null;

    /// <summary>
    /// True while a field for an address or an account is there. The lists stay then, whatever is clicked:
    /// what goes into such a field is copied from another window, and a click there must not take the
    /// field away with what is in it.
    /// </summary>
    public bool KeepsListsOpen => IsAdding || Lists.Any(list => list.IsChoosingAccount);

    /// <summary>The accounts a list can sign in with; null where no list is signed in to.</summary>
    public IMeerkatAccounts? Accounts => _tokens?.Accounts;

    /// <summary>Done once the address that was typed last was looked at. Tests wait for it.</summary>
    public Task Checked { get; private set; } = Task.CompletedTask;

    /// <summary>What the lists say about a plugin, as far as they were read; null if it is on none.</summary>
    public PluginDescription? Find(string id) =>
        _plugins.FirstOrDefault(plugin => string.Equals(plugin.Id, id, StringComparison.OrdinalIgnoreCase));

    partial void OnQueryChanged(string value) => Filter();

    partial void OnKeepsUpToDateChanged(bool value) => Choose();

    partial void OnNewListChanged(string value)
    {
        // An account goes with the address it was chosen for: another address is another host, which gets nothing of its token.
        _clearingAccount = true;
        NewAccountId = null;
        _clearingAccount = false;
        AsksForAccount = false;
        Check();
    }

    partial void OnNewAccountIdChanged(string? value)
    {
        if (!_clearingAccount)
        {
            Check();
        }
    }

    private void Check()
    {
        _checking?.Cancel();
        _checking = new CancellationTokenSource();
        _found = null;
        FoundName = null;
        FoundDetail = null;
        ListError = null;
        IsChecking = false;
        Checked = string.IsNullOrWhiteSpace(NewList)
            ? Task.CompletedTask
            : CheckAsync(NewList, Accounts?.Find(NewAccountId)?.Id, _checking.Token);
    }

    // The fields go with the lists: opened again, they show what is there and nothing half typed.
    partial void OnShowsListsChanged(bool value)
    {
        if (!value)
        {
            CancelAdd();
            foreach (var list in Lists)
            {
                list.CloseAccountCommand.Execute(null);
            }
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
            list.Follow();
            try
            {
                var text = await _source.ReadAsync(address, _tokens?.Of(address), cancellationToken);
                _read[address] = (PluginList.Parse(text), _now());
                _store?.Save(address, text);
                list.Failed = false;
            }
            catch (Exception exception) when (exception is HttpRequestException or FormatException or OperationCanceledException)
            {
                // What was shown of it before stays: an old list is better than none.
                list.Failed = true;
                var why = exception switch
                {
                    OperationCanceledException => "the website did not answer in time.",
                    HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } when list.HasToken =>
                        $"{address.Host} did not take the access token. Renew it on the page Accounts, or choose another account at the list.",
                    HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } when list.CanSignIn =>
                        $"{address.Host} asks for a sign-in. Choose an account at the list.",
                    _ => exception.Message,
                };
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

        // The account first: a list that is added without it could not be read again.
        if (found.AccountId is { } account)
        {
            _tokens?.Choose(found.Address, account);
        }

        _read[found.Address] = (found.Plugins, _now());
        _store?.Save(found.Address, found.Text);
        var list = Added(found.Address, isUsed: true, keepsUpToDate: false);
        list.IsNew = true;
        Lists.Add(list);
        CancelAdd();
        Choose();
    }

    // A row says that something about its token changed: what the page says about tokens, or that a field for one is there.
    private void Told()
    {
        OnPropertyChanged(nameof(Info));
        OnPropertyChanged(nameof(KeepsListsOpen));
    }

    private PluginListViewModel Added(Uri address, bool isUsed, bool keepsUpToDate) =>
        new(address, isUsed, Choose, Remove, _tokens, Told, keepsUpToDate);

    // A row offers to keep its plugins up to date where that says something: for a list that was added and is read, while it is switched on at all.
    private void Offer()
    {
        foreach (var list in Lists)
        {
            list.CanKeepUpToDate = KeepsUpToDate && !list.IsPublic && list.IsUsed;
        }
    }

    /// <summary>
    /// Looks at what was typed once nothing more is typed for a moment, and asks the address for its
    /// list. Typing on takes the question back.
    /// </summary>
    private async Task CheckAsync(string typed, string? accountId, CancellationToken cancellationToken)
    {
        var token = Accounts?.ReadToken(accountId);
        string? text = null;
        Uri? asked = null;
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

            if (token is not null && !PluginListTokens.IsToken(token))
            {
                ListError = "The token of this account cannot be sent: it has a blank or another character in it that no token has.";
                return;
            }

            asked = address;
            IsChecking = true;
            text = await _source.ReadAsync(address, token, cancellationToken);
            var plugins = PluginList.Parse(text);
            cancellationToken.ThrowIfCancellationRequested();
            _found = (address, text, plugins, token is null ? null : accountId);
            FoundDetail = Count(plugins.Count);
            FoundName = address.Host;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Something else was typed, or the field is gone.
            return;
        }
        catch (HttpRequestException exception) when (Accounts is not null && asked is not null && WantsSignIn(exception.StatusCode))
        {
            // A server that wants a sign-in says so, or says there is nothing: it does not tell strangers what it has.
            AsksForAccount = true;
            var answer = $"the server answered {(int)exception.StatusCode!.Value} {new HttpResponseMessage(exception.StatusCode.Value).ReasonPhrase}".TrimEnd();
            ListError = (token, exception.StatusCode) switch
            {
                (null, HttpStatusCode.NotFound) => $"No plugin list at this address · {answer}. If the list needs a sign-in, choose an account with an access token for {asked.Host}.",
                (null, _) => $"This list needs a sign-in · {answer}. Choose an account with an access token for {asked.Host}.",
                (_, HttpStatusCode.NotFound) => $"No plugin list at this address that the token may read · {answer}",
                _ => $"{asked.Host} did not take the access token · {answer}",
            };
        }
        catch (Exception exception) when (exception is HttpRequestException or FormatException or OperationCanceledException)
        {
            ListError = "No plugin list at this address · " + exception switch
            {
                HttpRequestException { StatusCode: { } status } => $"the server answered {(int)status} {new HttpResponseMessage(status).ReasonPhrase}".TrimEnd(),
                FormatException when IsPage(text) =>
                    "what is there is a page of the website, as one to sign in is. A list behind a sign-in is read from an address that takes an access token",
                FormatException => "what is there is not a list of plugins",
                OperationCanceledException => "the server did not answer in time",
                _ => exception.Message,
            };
        }

        IsChecking = false;
    }

    private static bool WantsSignIn(HttpStatusCode? status) =>
        status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound;

    // A website that wants a sign-in in the browser sends whoever asks to its page for that, which answers as any page does.
    private static bool IsPage(string? text) =>
        text?.TrimStart() is { } start
        && (start.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) || start.StartsWith("<html", StringComparison.OrdinalIgnoreCase));

    private void Remove(PluginListViewModel list)
    {
        if (!list.CanRemove || !Lists.Remove(list))
        {
            return;
        }

        _read.Remove(list.Address);
        _store?.Forget(list.Address);

        // What it signed in with goes with it; the account stays, for whatever else uses it.
        _tokens?.Forget(list.Address);
        Choose();
    }

    // The rows are what the user sees, so what is read and what is stored follows from them.
    private void Choose()
    {
        var added = Lists.Where(list => !list.IsPublic).ToList();
        _choice = new PluginListChoice(
            Lists.First(list => list.IsPublic).IsUsed,
            [.. added.Select(list => list.Address.AbsoluteUri)],
            [.. added.Where(list => !list.IsUsed).Select(list => list.Address.AbsoluteUri)])
        {
            KeepUpToDate = KeepsUpToDate,
            KeptUpToDate = [.. added.Where(list => list.KeepsUpToDate).Select(list => list.Address.AbsoluteUri)],
        };
        Offer();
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
                    several ? list.Name : null,
                    list.Address,
                    _isHeld?.Invoke(plugin) == true));
            }
        }

        _plugins = plugins;
        _cards = cards;
        foreach (var card in _cards)
        {
            card.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ListedPluginViewModel.Question))
                {
                    OnPropertyChanged(nameof(Question));
                }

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
        OnPropertyChanged(nameof(KeepsUpToDateInfo));
        OnPropertyChanged(nameof(KeepsListsOpen));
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

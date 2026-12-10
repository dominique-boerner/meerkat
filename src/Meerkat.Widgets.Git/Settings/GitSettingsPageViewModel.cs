using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.ViewModels;

namespace Meerkat.Widgets.Git.Settings;

/// <summary>A project or repository of the provider, and whether the widget shows it.</summary>
public sealed partial class ProjectOptionViewModel(GitProject project, bool isSelected) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOffered))]
    private bool _isSelected = isSelected;

    /// <summary>False while the project is hidden by the search text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOffered))]
    private bool _isVisible = true;

    public GitProject Project { get; } = project;

    /// <summary>True while the project is among those to add: not shown by the widget yet, and not hidden by the search.</summary>
    public bool IsOffered => IsVisible && !IsSelected;

    [RelayCommand]
    private void Add() => IsSelected = true;

    /// <summary>Takes the project off the widget; it stays among those to add.</summary>
    [RelayCommand]
    private void Remove() => IsSelected = false;
}

public enum GitConnectionState
{
    /// <summary>No token is stored and none was entered.</summary>
    NotConnected,
    Connecting,
    Connected,
    Failed,
}

public sealed partial class GitSettingsPageViewModel : ObservableObject
{
    private readonly GitSettingsSource _settingsSource;
    private readonly IGitProviderFactory _providerFactory;
    private readonly IOverlayCommands? _overlayCommands;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGitLab))]
    [NotifyPropertyChangedFor(nameof(IsGitHub))]
    [NotifyPropertyChangedFor(nameof(AccountLabel))]
    [NotifyPropertyChangedFor(nameof(AccountPurpose))]
    [NotifyPropertyChangedFor(nameof(ProjectsLabel))]
    [NotifyPropertyChangedFor(nameof(ProjectsHeading))]
    [NotifyPropertyChangedFor(nameof(AddProjectLabel))]
    [NotifyPropertyChangedFor(nameof(ProviderName))]
    [NotifyPropertyChangedFor(nameof(CanCreateToken))]
    private GitProviderKind _provider;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreateToken))]
    private string _serverUrl;

    /// <summary>True while there is a token to sign in with at the provider and server that are set.</summary>
    [ObservableProperty]
    private bool _hasStoredToken;

    // Which account signs in, and the provider and server it was chosen for.
    private string? _accountId;
    private string? _accountChosenFor;

    [ObservableProperty]
    private string _cloudflareClientId;

    /// <summary>A newly entered client secret of Cloudflare Access; empty keeps the stored one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStoredCloudflareSecretPlaceholder))]
    private string _cloudflareSecret = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStoredCloudflareSecretPlaceholder))]
    private bool _hasStoredCloudflareSecret;

    [ObservableProperty]
    private bool _onlyMyBranches;

    [ObservableProperty]
    private double _intervalSeconds;

    [ObservableProperty]
    private GitConnectionState _connectionState;

    [ObservableProperty]
    private string _connectionStatus = string.Empty;

    [ObservableProperty]
    private string _projectFilter = string.Empty;

    /// <summary>True while provider, token and what a server behind Cloudflare Access needs are shown for entering.</summary>
    [ObservableProperty]
    private bool _isSignInOpen;

    /// <summary>True while the projects that can be added are offered.</summary>
    [ObservableProperty]
    private bool _isAdding;

    public GitSettingsPageViewModel(GitSettingsSource settingsSource, IGitProviderFactory providerFactory, IOverlayCommands? overlayCommands = null)
    {
        _settingsSource = settingsSource;
        _providerFactory = providerFactory;
        _overlayCommands = overlayCommands;

        var current = settingsSource.Current;
        _provider = current.Provider;
        _serverUrl = current.ServerUrl;
        _onlyMyBranches = current.OnlyMyBranches;
        _intervalSeconds = current.IntervalSeconds;
        _cloudflareClientId = current.CloudflareAccessClientId;
        _accountId = current.AccountId;
        _accountChosenFor = current.AccountChosenFor;
        foreach (var project in current.Projects)
        {
            AddProject(project, isSelected: true);
        }

        _hasStoredToken = !string.IsNullOrEmpty(settingsSource.ReadToken(current));
        _hasStoredCloudflareSecret = !string.IsNullOrEmpty(settingsSource.ReadCloudflareSecret(current));

        // Without a token the first thing to do here is to choose an account.
        _isSignInOpen = !_hasStoredToken;

        // With a stored token the page connects right away, so the connection and all projects are visible
        // without the user having to ask for them.
        Initialization = _hasStoredToken ? ConnectAsync() : Task.CompletedTask;
    }

    /// <summary>Raised when something that is stored was changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Completes when the automatic connection attempt made while opening the page has finished.</summary>
    public Task Initialization { get; }

    public ObservableCollection<ProjectOptionViewModel> Projects { get; } = [];

    public bool IsGitLab
    {
        get => Provider == GitProviderKind.GitLab;
        set => SelectProvider(value, GitProviderKind.GitLab);
    }

    public bool IsGitHub
    {
        get => Provider == GitProviderKind.GitHub;
        set => SelectProvider(value, GitProviderKind.GitHub);
    }

    /// <summary>The accounts the field offers; null where there are none to choose from.</summary>
    public IMeerkatAccounts? Accounts => _settingsSource.Accounts;

    /// <summary>
    /// The account that signs in at the provider and server as they are set; null while none was chosen for
    /// them. Choosing one connects right away, so that it shows at once whether its token works.
    /// </summary>
    public string? AccountId
    {
        get => ToSettings().BoundAccountId;
        set
        {
            if (value == AccountId)
            {
                return;
            }

            _accountId = value;
            _accountChosenFor = value is null ? null : ToSettings().SecretKey;
            OnPropertyChanged();
            HasStoredToken = !string.IsNullOrEmpty(_settingsSource.ReadToken(ToSettings()));
            Changed?.Invoke(this, EventArgs.Empty);
            if (value is null)
            {
                // The account is gone, or the user signed out: nothing is connected any more.
                ConnectionState = GitConnectionState.NotConnected;
                ConnectionStatus = string.Empty;
            }
            else
            {
                Connection = ConnectAsync();
            }
        }
    }

    /// <summary>Completes when the attempt to connect that choosing an account started has finished.</summary>
    public Task Connection { get; private set; } = Task.CompletedTask;

    public string AccountLabel => $"Account with a personal access token ({GitTerminology.For(Provider).TokenScopeHint})";

    /// <summary>What the account is needed for; the field says it while none is chosen.</summary>
    public string AccountPurpose =>
        $"Git signs in to {GitTerminology.For(Provider).ProviderName} with this account to read your {GitTerminology.For(Provider).PipelinesTitle.ToLowerInvariant()} and reviews.";

    /// <summary>Null without a shell to open it, and for a server whose address is none or not https.</summary>
    public Uri? TokenPageUrl =>
        Uri.TryCreate(ServerUrl.Trim(), UriKind.Absolute, out var server) && server.Scheme == Uri.UriSchemeHttps
            ? GitTokenPage.For(Provider, server)
            : null;

    public bool CanCreateToken => _overlayCommands is not null && TokenPageUrl is not null;

    public string ProjectsLabel => Provider == GitProviderKind.GitHub ? "Repositories" : "Projects";

    public string ProviderName => Provider == GitProviderKind.GitHub ? "GitHub" : "GitLab";

    public string ProjectsHeading => ProjectsLabel.ToUpperInvariant();

    /// <summary>How many of the projects the provider lists the widget shows.</summary>
    public string ProjectsCount => $"{Projects.Count(option => option.IsSelected)} of {Projects.Count}";

    public string AddProjectLabel => Provider == GitProviderKind.GitHub ? "+ Add a repository …" : "+ Add a project …";

    public bool ShowStoredCloudflareSecretPlaceholder => HasStoredCloudflareSecret && CloudflareSecret.Length == 0;

    /// <summary>False for github.com, whose API is on another host and never gets the service token.</summary>
    public bool CanUseCloudflareAccess =>
        !(IsGitHub && string.Equals(ServerUrl.Trim().TrimEnd('/'), GitWidgetSettings.DefaultGitHubUrl, StringComparison.OrdinalIgnoreCase));

    /// <summary>Tells which server the client secret is entered for.</summary>
    public string CloudflareServerHint => ToSettings().CloudflareAccessServer is { } server
        ? $"Sent over HTTPS to {server} only."
        : "Needs a server URL that starts with https://.";

    public GitWidgetSettings ToSettings() => new()
    {
        Provider = Provider,
        ServerUrl = ServerUrl.Trim(),
        Projects = [.. Projects.Where(option => option.IsSelected).Select(option => option.Project)],
        OnlyMyBranches = OnlyMyBranches,
        IntervalSeconds = IntervalSeconds,
        CloudflareAccessClientId = CloudflareClientId?.Trim() ?? string.Empty,
        AccountId = _accountId,
        AccountChosenFor = _accountChosenFor,
    };

    [RelayCommand]
    private Task TestConnectionAsync() => ConnectAsync();

    [RelayCommand]
    private void ToggleSignIn() => IsSignInOpen = !IsSignInOpen;

    /// <summary>Opens the page of the provider that makes a token, filled in with what the widget needs.</summary>
    [RelayCommand]
    private void CreateToken()
    {
        if (_overlayCommands is not null && TokenPageUrl is { } url)
        {
            _overlayCommands.OpenUrl(url);
        }
    }

    /// <summary>Lets go of the account, which stays on the page Accounts, and removes what else the connection stored.</summary>
    [RelayCommand]
    private void SignOut()
    {
        _settingsSource.RemoveToken(ToSettings());
        _accountId = null;
        _accountChosenFor = null;
        OnPropertyChanged(nameof(AccountId));
        HasStoredToken = false;
        HasStoredCloudflareSecret = false;
        CloudflareSecret = string.Empty;
        ConnectionState = GitConnectionState.NotConnected;
        ConnectionStatus = "Signed out. The account is still on the page Accounts.";

        // The widget still works with the token it was started with; announcing the settings makes it let go.
        Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void RemoveCloudflareSecret()
    {
        _settingsSource.RemoveCloudflareSecret(ToSettings());
        HasStoredCloudflareSecret = false;
        CloudflareSecret = string.Empty;
        ConnectionState = GitConnectionState.NotConnected;
        ConnectionStatus = "The Cloudflare Access client secret was removed.";
        Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnCloudflareClientIdChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnOnlyMyBranchesChanged(bool value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnIntervalSecondsChanged(double value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnServerUrlChanged(string? oldValue, string newValue)
    {
        var settings = ToSettings();
        var before = new GitWidgetSettings { ServerUrl = oldValue?.Trim() ?? string.Empty };
        if (before.CloudflareAccessServer != settings.CloudflareAccessServer)
        {
            // A client secret is entered for one server. What was typed for the last one must not reach the next.
            CloudflareSecret = string.Empty;
            HasStoredCloudflareSecret = !string.IsNullOrEmpty(_settingsSource.ReadCloudflareSecret(settings));
        }

        OnPropertyChanged(nameof(CloudflareServerHint));
        OnPropertyChanged(nameof(CanUseCloudflareAccess));
        FollowDestination();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnProjectFilterChanged(string value)
    {
        foreach (var option in Projects)
        {
            option.IsVisible = value.Length == 0 || option.Project.Name.Contains(value.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    private async Task ConnectAsync()
    {
        ConnectionState = GitConnectionState.Connecting;
        ConnectionStatus = "Connecting …";
        try
        {
            var settings = ToSettings();
            var token = _settingsSource.ReadToken(settings);
            var newSecret = CloudflareSecret.Trim();
            if (newSecret.Length > 0 && settings.CloudflareAccessClientId.Length == 0)
            {
                throw new GitProviderException(GitFailureKind.Other, "Enter the Cloudflare Access client id too.");
            }

            var cloudflareAccess = newSecret.Length > 0
                ? new CloudflareAccessCredentials(settings.CloudflareAccessClientId, newSecret)
                : _settingsSource.ReadCloudflareAccess(settings);
            using var provider = _providerFactory.Create(settings, token, cloudflareAccess)
                ?? throw new GitProviderException(GitFailureKind.Unauthorized, "Choose an account first.");

            var userName = await provider.GetUserNameAsync(CancellationToken.None);
            var available = await provider.ListProjectsAsync(CancellationToken.None);

            // Keep what was selected, including projects the provider no longer lists first.
            var selected = Projects.Where(option => option.IsSelected).Select(option => option.Project).ToList();
            Projects.Clear();
            foreach (var project in selected.Concat(available.Where(project => selected.All(chosen => chosen.Id != project.Id))))
            {
                AddProject(project, selected.Any(chosen => chosen.Id == project.Id));
            }

            OnProjectFilterChanged(ProjectFilter);
            ConnectionState = GitConnectionState.Connected;
            ConnectionStatus = $"Connected as {userName}";

            // A client secret that just proved itself is kept; one that failed never reaches the secret store.
            // Nor does one whose server URL was changed meanwhile, which emptied it.
            if (newSecret.Length > 0 && CloudflareSecret.Trim() == newSecret)
            {
                _settingsSource.Update(settings, newSecret);
                HasStoredCloudflareSecret = true;
                CloudflareSecret = string.Empty;
            }
        }
        catch (Exception exception)
        {
            ConnectionState = GitConnectionState.Failed;
            ConnectionStatus = exception.Message;
        }

        OnPropertyChanged(nameof(ProjectsCount));
    }

    private void AddProject(GitProject project, bool isSelected)
    {
        var option = new ProjectOptionViewModel(project, isSelected);
        option.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProjectOptionViewModel.IsSelected))
            {
                OnPropertyChanged(nameof(ProjectsCount));
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };
        Projects.Add(option);
    }

    /// <summary>
    /// Provider or server are others now: the account that was chosen for the last ones does not sign in
    /// here, and the field shows the one chosen for these, if any. A token that an earlier version stored
    /// for them becomes an account on the way.
    /// </summary>
    private void FollowDestination()
    {
        var settings = ToSettings();
        if (_settingsSource.TakeOverToken(settings))
        {
            _accountId = settings.AccountId;
            _accountChosenFor = settings.AccountChosenFor;
        }

        OnPropertyChanged(nameof(AccountId));
        HasStoredToken = !string.IsNullOrEmpty(_settingsSource.ReadToken(ToSettings()));
    }

    private void SelectProvider(bool isSelected, GitProviderKind kind)
    {
        if (!isSelected || Provider == kind)
        {
            return;
        }

        // Follow the provider with the server address unless the user entered one of their own.
        if (ServerUrl is GitWidgetSettings.DefaultGitLabUrl or GitWidgetSettings.DefaultGitHubUrl or "")
        {
            ServerUrl = kind == GitProviderKind.GitHub ? GitWidgetSettings.DefaultGitHubUrl : GitWidgetSettings.DefaultGitLabUrl;
        }

        // Projects belong to one provider and mean nothing to the other.
        Projects.Clear();
        Provider = kind;
        OnPropertyChanged(nameof(CanUseCloudflareAccess));

        // An account is chosen for one provider and server, so the other provider may or may not have one.
        FollowDestination();
        ConnectionState = GitConnectionState.NotConnected;
        ConnectionStatus = string.Empty;
        OnPropertyChanged(nameof(ProjectsCount));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

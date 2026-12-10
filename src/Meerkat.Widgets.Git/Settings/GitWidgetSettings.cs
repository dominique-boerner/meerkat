using System.Text.Json.Serialization;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Widgets.Git.Settings;

public sealed class GitWidgetSettings
{
    public const string DefaultGitLabUrl = "https://gitlab.com";
    public const string DefaultGitHubUrl = "https://github.com";

    public const double MinimumIntervalSeconds = 15;

    public GitProviderKind Provider { get; set; } = GitProviderKind.GitLab;

    public string ServerUrl { get; set; } = DefaultGitLabUrl;

    /// <summary>Projects whose pipelines are shown.</summary>
    public List<GitProject> Projects { get; set; } = [];

    /// <summary>Limits pipelines to those triggered by the signed-in user.</summary>
    public bool OnlyMyBranches { get; set; } = true;

    public double IntervalSeconds { get; set; } = 60;

    /// <summary>
    /// Client id of the service token for a server behind Cloudflare Access; empty without one. The client
    /// secret belongs to it and is kept in the secret store only.
    /// </summary>
    public string CloudflareAccessClientId { get; set; } = string.Empty;

    // Frequent polling quickly exhausts the request quota of the hosting service.
    [JsonIgnore]
    public TimeSpan Interval =>
        TimeSpan.FromSeconds(double.IsFinite(IntervalSeconds) ? Math.Max(MinimumIntervalSeconds, IntervalSeconds) : MinimumIntervalSeconds);

    /// <summary>
    /// The account whose token the widget signs in with, as the page Accounts of the settings has it;
    /// null while none is chosen. Only the account is kept here, never the token.
    /// </summary>
    public string? AccountId { get; set; }

    /// <summary>
    /// The provider and server the account was chosen for, as <see cref="SecretKey"/> names them. An
    /// account belongs to no server, so the widget remembers where it was meant to go: once the
    /// provider or the server URL is another, the token is not sent there before the user chose again.
    /// </summary>
    public string? AccountChosenFor { get; set; }

    /// <summary>The account to sign in with at the provider and server that are set; null if none was chosen for them.</summary>
    [JsonIgnore]
    public string? BoundAccountId => AccountId is { Length: > 0 } id && AccountChosenFor == SecretKey ? id : null;

    /// <summary>
    /// Names provider and server. Before there were accounts the token was stored under this name, and a
    /// connection that is set up without the UI still stores it there; see <see cref="GitSettingsSource.TakeOverToken"/>.
    /// </summary>
    [JsonIgnore]
    public string SecretKey =>
        $"git/{Provider}/{(Uri.TryCreate(ServerUrl, UriKind.Absolute, out var url) ? url.Host : ServerUrl)}".ToLowerInvariant();

    /// <summary>
    /// Host and port of an https server URL, which a Cloudflare Access client secret is bound to; null for
    /// any other address, to which none is ever sent.
    /// </summary>
    [JsonIgnore]
    public string? CloudflareAccessServer =>
        Uri.TryCreate(ServerUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
            ? $"{url.Host}:{url.Port}".ToLowerInvariant()
            : null;

    /// <summary>Part of the key is the server, so a changed server URL finds no secret to send there.</summary>
    [JsonIgnore]
    public string? CloudflareAccessSecretKey =>
        CloudflareAccessServer is { } server ? $"git/cloudflare-access/{server}" : null;
}

public sealed class GitSettingsSource
{
    private readonly IWidgetSecretStore _secrets;
    private readonly IWidgetSettingsStore _store;
    private readonly IMeerkatAccounts? _accounts;
    private GitWidgetSettings? _current;
    private bool _isTakingOver;

    /// <param name="accounts">The accounts of the user, one of which the widget signs in with; without them, only a token stored under the name of the connection is found.</param>
    public GitSettingsSource(IWidgetSettingsStore store, IWidgetSecretStore secrets, IMeerkatAccounts? accounts = null)
    {
        _store = store;
        _secrets = secrets;
        _accounts = accounts;

        // Settings changed from outside, such as in the settings file, replace what was loaded.
        store.Reloaded += (_, _) =>
        {
            _current = null;
            Changed?.Invoke(this, EventArgs.Empty);
        };

        if (accounts is not null)
        {
            // A token that was renewed is the token to go on with, and an account that was removed leaves none.
            accounts.Changed += (_, _) =>
            {
                if (!_isTakingOver)
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            };
        }
    }

    public event EventHandler? Changed;

    /// <summary>The accounts the page offers to sign in with; null where there are none to choose from.</summary>
    public IMeerkatAccounts? Accounts => _accounts;

    public GitWidgetSettings Current
    {
        get
        {
            if (_current is null)
            {
                _current = _store.Load<GitWidgetSettings>(GitWidget.WidgetId);
                if (TakeOverToken(_current))
                {
                    _store.Save(GitWidget.WidgetId, _current);
                }

                TellUse(_current);
            }

            return _current;
        }
    }

    /// <summary>
    /// The token to sign in with: that of the account chosen for this provider and server. Where none is
    /// chosen, a token stored under the name of the connection still counts, as a connection set up
    /// without the UI has it and nothing else.
    /// </summary>
    public string? ReadToken(GitWidgetSettings settings) =>
        _accounts is not null && settings.BoundAccountId is { } account
            ? _accounts.ReadToken(account)
            : ReadTokenOfConnection(settings);

    /// <summary>
    /// Makes an account of a token that is stored under the name of the connection, as it was before
    /// there were accounts and as a connection set up without the UI stores it, and chooses that account
    /// for the connection. The token then lives in one place, the page Accounts, where it is renewed.
    /// </summary>
    /// <returns>True if the settings name an account now that they did not name before; they are not stored here.</returns>
    public bool TakeOverToken(GitWidgetSettings settings)
    {
        if (_accounts is null || settings.BoundAccountId is not null || ReadTokenOfConnection(settings) is not { } token)
        {
            return false;
        }

        _isTakingOver = true;
        try
        {
            var host = Uri.TryCreate(settings.ServerUrl, UriKind.Absolute, out var url) ? url.Host : settings.ServerUrl.Trim();
            var name = $"{(settings.Provider == GitProviderKind.GitHub ? "GitHub" : "GitLab")} ({host})";
            var taken = _accounts.All().Select(account => account.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var number = 2; taken.Contains(name) && number < 100; number++)
            {
                name = $"{name.Split(" #")[0]} #{number}";
            }

            if (_accounts.Add(name, token).Account is not { } added)
            {
                // Not taken: the token stays where it is and signs in from there.
                return false;
            }

            settings.AccountId = added.Id;
            settings.AccountChosenFor = settings.SecretKey;
            _secrets.Delete(settings.SecretKey);
            return true;
        }
        finally
        {
            _isTakingOver = false;
        }
    }

    /// <summary>Removes the connection's secrets: a token stored under its name and, if there is one, the secret of Cloudflare Access. An account stays.</summary>
    public void RemoveToken(GitWidgetSettings settings)
    {
        _secrets.Delete(settings.SecretKey);
        RemoveCloudflareSecret(settings);
    }

    private string? ReadTokenOfConnection(GitWidgetSettings settings) =>
        _secrets.Read(settings.SecretKey) is { } token && !string.IsNullOrWhiteSpace(token) ? token.Trim() : null;

    public string? ReadCloudflareSecret(GitWidgetSettings settings) =>
        settings.CloudflareAccessSecretKey is { } key ? _secrets.Read(key) : null;

    public void RemoveCloudflareSecret(GitWidgetSettings settings)
    {
        if (settings.CloudflareAccessSecretKey is { } key)
        {
            _secrets.Delete(key);
        }
    }

    /// <summary>Null unless there is a client id and a secret that was stored for this very server.</summary>
    public CloudflareAccessCredentials? ReadCloudflareAccess(GitWidgetSettings settings) =>
        !string.IsNullOrWhiteSpace(settings.CloudflareAccessClientId)
        && ReadCloudflareSecret(settings) is { } secret
        && !string.IsNullOrWhiteSpace(secret)
            ? new CloudflareAccessCredentials(settings.CloudflareAccessClientId, secret)
            : null;

    /// <param name="newCloudflareSecret">Replaces the stored client secret of Cloudflare Access; null or empty keeps it.</param>
    public void Update(GitWidgetSettings settings, string? newCloudflareSecret = null)
    {
        if (!string.IsNullOrWhiteSpace(newCloudflareSecret) && settings.CloudflareAccessSecretKey is { } key)
        {
            _secrets.Write(key, newCloudflareSecret.Trim());
        }

        _current = settings;
        _store.Save(GitWidget.WidgetId, settings);
        TellUse(settings);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // The page Accounts says who uses an account, and names Git before the account is removed.
    private void TellUse(GitWidgetSettings settings) => _accounts?.Uses([settings.BoundAccountId], "Git");
}

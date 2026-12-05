using System.Text.Json.Serialization;
using Meerkat.Abstractions;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Widgets.Git.Settings;

public sealed class GitWidgetSettings
{
    public const string DefaultGitLabUrl = "https://gitlab.com";
    public const string DefaultGitHubUrl = "https://github.com";

    private const double MinimumIntervalSeconds = 15;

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

    /// <summary>The token is stored per provider and server, so switching back and forth keeps both.</summary>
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
    private GitWidgetSettings? _current;

    public GitSettingsSource(IWidgetSettingsStore store, IWidgetSecretStore secrets)
    {
        _store = store;
        _secrets = secrets;

        // Settings changed from outside, such as in the settings file, replace what was loaded.
        store.Reloaded += (_, _) =>
        {
            _current = null;
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Changed;

    public GitWidgetSettings Current => _current ??= _store.Load<GitWidgetSettings>(GitWidget.WidgetId);

    public string? ReadToken(GitWidgetSettings settings) => _secrets.Read(settings.SecretKey);

    /// <summary>Removes the connection's secrets: the token and, if there is one, that of Cloudflare Access.</summary>
    public void RemoveToken(GitWidgetSettings settings)
    {
        _secrets.Delete(settings.SecretKey);
        RemoveCloudflareSecret(settings);
    }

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

    /// <param name="newToken">Replaces the stored token; null or empty keeps it.</param>
    /// <param name="newCloudflareSecret">Likewise for the client secret of Cloudflare Access.</param>
    public void Update(GitWidgetSettings settings, string? newToken, string? newCloudflareSecret = null)
    {
        if (!string.IsNullOrWhiteSpace(newToken))
        {
            _secrets.Write(settings.SecretKey, newToken.Trim());
        }

        if (!string.IsNullOrWhiteSpace(newCloudflareSecret) && settings.CloudflareAccessSecretKey is { } key)
        {
            _secrets.Write(key, newCloudflareSecret.Trim());
        }

        _current = settings;
        _store.Save(GitWidget.WidgetId, settings);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

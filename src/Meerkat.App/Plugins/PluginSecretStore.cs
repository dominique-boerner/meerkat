using Meerkat.Abstractions;

namespace Meerkat.App.Plugins;

/// <summary>
/// The secret store as a plugin gets it: without the keys Meerkat keeps its own tokens and passwords
/// under. This stops a plugin from reading them in passing, not one that means to: it runs in the
/// process of Meerkat and can reach whatever Meerkat can.
/// </summary>
public sealed class PluginSecretStore(IWidgetSecretStore secrets) : IWidgetSecretStore
{
    // What the built-in widgets and the list of machines use, including the keys of earlier versions.
    private static readonly string[] OwnPrefixes = ["docker/", "git/", "machine/", "server/"];

    public string? Read(string key) => IsOwn(key) ? null : secrets.Read(key);

    public void Write(string key, string secret) => secrets.Write(Allowed(key), secret);

    public void Delete(string key) => secrets.Delete(Allowed(key));

    // The Credential Manager does not tell keys apart by case.
    private static bool IsOwn(string key) => OwnPrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static string Allowed(string key) => IsOwn(key)
        ? throw new UnauthorizedAccessException($"The secret '{key}' belongs to Meerkat. A plugin keeps its secrets under keys of its own.")
        : key;
}

/// <summary>The services a widget or an extension of a plugin is created with: those of Meerkat, with the secret store narrowed.</summary>
public sealed class PluginServices(IServiceProvider services) : IServiceProvider
{
    public object? GetService(Type serviceType)
    {
        if (serviceType == typeof(IServiceProvider))
        {
            return this;
        }

        var service = services.GetService(serviceType);
        return service is IWidgetSecretStore secrets ? new PluginSecretStore(secrets) : service;
    }
}

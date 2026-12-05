using Meerkat.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Platform.Windows;

public static class WindowsPlatform
{
    /// <summary>
    /// Registers what Windows does for the interfaces of Meerkat.Platform. The start of the program
    /// calls it, and is the only place that knows which operating system Meerkat runs on.
    /// </summary>
    public static IServiceCollection AddWindowsPlatform(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IAppPaths, WindowsAppPaths>(_ => new WindowsAppPaths());
        services.AddSingleton<IWidgetSecretStore>(_ => new CredentialManagerSecretStore());
        services.AddSingleton<IAutostart>(_ => new RegistryAutostart(
            Environment.ProcessPath ?? throw new InvalidOperationException("The path of the running program is unknown.")));
        return services;
    }
}

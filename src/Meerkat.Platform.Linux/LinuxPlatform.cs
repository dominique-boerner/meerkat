using Meerkat.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Platform.Linux;

public static class LinuxPlatform
{
    /// <summary>
    /// Registers what Linux does for the interfaces of Meerkat.Platform. The start of the program calls
    /// it, and is the only place that knows which operating system Meerkat runs on.
    /// </summary>
    public static IServiceCollection AddLinuxPlatform(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IAppPaths>(_ => new LinuxAppPaths());
        services.AddSingleton<IWidgetSecretStore>(_ => new SecretServiceSecretStore());
        services.AddSingleton<IAutostart>(_ => new XdgAutostart(LinuxApplication.ExecutablePath));
        services.AddSingleton<IPowerStatus>(_ => new LinuxPowerStatus());
        services.AddSingleton<IUpdateInstaller>(_ => new NoUpdateInstaller());
        services.AddSingleton<IInstallationRecord>(_ => new NoInstallationRecord());
        services.AddSingleton<IScreenCaptureExclusion>(_ => new NoScreenCaptureExclusion());
        services.AddSingleton<IMonitorNames>(_ => new NoMonitorNames());
        services.AddSingleton<IPointerPosition>(_ => new NoPointerPosition());
        services.AddSingleton<ISystemAnimations>(_ => new SystemAnimationsAlwaysOn());
        services.AddSingleton<IGlobalShortcuts>(_ => new NoGlobalShortcuts());
        services.AddSingleton<IOverlayWindows>(_ => new PlainOverlayWindows());
        return services;
    }
}

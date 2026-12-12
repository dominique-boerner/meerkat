using Meerkat.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Tmds.DBus.Protocol;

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
        services.AddSingleton<IUpdateInstaller>(_ => ArchiveInstaller.ForCurrentProcess());
        services.AddSingleton<IUpdateHandOver>(_ => ArchiveHandOver.ForCurrentProcess());
        services.AddSingleton<IInstallationRecord>(_ => new NoInstallationRecord());
        services.AddSingleton<IScreenCaptureExclusion>(_ => new NoScreenCaptureExclusion());
        services.AddSingleton<IMonitorNames>(_ => new NoMonitorNames());
        services.AddSingleton<ISystemAnimations>(_ => new SystemAnimationsAlwaysOn());
        services.AddSingleton<IDesktopNotifications>(_ => new DBusDesktopNotifications(LinuxApplication.Id, DBusAddress.Session));

        // The portal only knows an application that has a desktop entry, so one is written first.
        services.AddSingleton<IGlobalShortcuts>(_ => new PortalGlobalShortcuts(
            new DBusShortcutsPortal(LinuxApplication.Id),
            () => DesktopEntry.Install(LinuxApplication.ExecutablePath)));

        // One connection to the X server answers both. Without an X server the windows stay as the
        // toolkit makes them and the pointer has no place, which the shell can live with.
        services.AddSingleton<IOverlayWindows>(_ => X11OverlayWindows.TryOpen() is { } x11 ? x11 : new PlainOverlayWindows());
        services.AddSingleton<IPointerPosition>(provider =>
            provider.GetRequiredService<IOverlayWindows>() as IPointerPosition ?? new NoPointerPosition());
        return services;
    }
}

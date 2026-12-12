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
        services.AddSingleton<IUpdateInstaller>(_ => ExecutableSwapInstaller.ForCurrentProcess());

        // Meerkat replaces itself here, so a download is never handed to the user.
        services.AddSingleton<IUpdateHandOver>(_ => new NoUpdateHandOver());
        services.AddSingleton<IInstallationRecord>(_ => new SetupRegistration(Environment.ProcessPath));
        services.AddSingleton<IGlobalShortcuts>(_ => new WindowsGlobalShortcuts());
        services.AddSingleton<IScreenCaptureExclusion>(_ => new CaptureExclusion(new ProcessCaptureWindows()));
        services.AddSingleton<IPowerStatus>(_ => new WindowsPowerStatus());
        services.AddSingleton<IOverlayWindows>(_ => new WindowsOverlayWindows());
        services.AddSingleton<IMonitorNames>(_ => new WindowsMonitorNames());
        services.AddSingleton<IPointerPosition>(_ => new WindowsPointerPosition());
        services.AddSingleton<ISystemAnimations>(_ => new WindowsSystemAnimations());
        services.AddSingleton<IDesktopNotifications>(_ => new WindowsDesktopNotifications());
        return services;
    }

    /// <summary>
    /// Does the work of a program that Windows started for one task of the platform only, such as putting
    /// an update in place with administrator rights. Call this at the very start of the program.
    /// </summary>
    /// <param name="writeVerifiedUpdate">
    /// Writes the executable of an update to the file it is given, or fails. It is asked with administrator
    /// rights, so it has to find the download and judge it by itself.
    /// </param>
    /// <returns>Null if the program was started for something else; otherwise the exit code to end with.</returns>
    public static int? TryRunAsHelper(IReadOnlyList<string> arguments, Action<string> writeVerifiedUpdate) =>
        ExecutableSwapInstaller.TryRunElevatedInstall(arguments, Environment.ProcessPath, writeVerifiedUpdate);
}

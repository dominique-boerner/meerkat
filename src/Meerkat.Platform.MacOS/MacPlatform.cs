using Meerkat.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Platform.MacOS;

public static class MacPlatform
{
    /// <summary>
    /// Registers what macOS does for the interfaces of Meerkat.Platform. The start of the program calls
    /// it, and is the only place that knows which operating system Meerkat runs on.
    /// </summary>
    public static IServiceCollection AddMacPlatform(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IAppPaths>(_ => new MacAppPaths());
        services.AddSingleton<IWidgetSecretStore>(_ => new KeychainSecretStore());
        services.AddSingleton<IAutostart>(_ => new LaunchAgentAutostart(MacApplication.ExecutablePath, MacApplication.BundlePath));
        services.AddSingleton<IPowerStatus>(_ => new MacPowerStatus());
        services.AddSingleton<IUpdateInstaller>(_ => AppBundleInstaller.ForCurrentProcess());
        services.AddSingleton<IUpdateHandOver>(_ => DiskImageHandOver.ForCurrentProcess());
        services.AddSingleton<IInstallationRecord>(_ => new NoInstallationRecord());
        services.AddSingleton<IScreenCaptureExclusion>(_ => new NoScreenCaptureExclusion());
        services.AddSingleton<IMonitorNames>(_ => new NoMonitorNames());
        services.AddSingleton<IDesktopNotifications>(_ => new MacDesktopNotifications(MacApplication.BundlePath));
        services.AddSingleton<ISystemAnimations>(_ => new MacSystemAnimations());
        services.AddSingleton<IGlobalShortcuts>(_ => new CarbonGlobalShortcuts());

        // The menu bar holds the icon, which opens the panel below it.
        services.AddSingleton<IMenuBarIcon>(_ => new MacMenuBarIcon());

        // One object answers both: it knows where the pointer is to let clicks through.
        services.AddSingleton<MacOverlayWindows>();
        services.AddSingleton<IOverlayWindows>(provider => provider.GetRequiredService<MacOverlayWindows>());
        services.AddSingleton<IPointerPosition>(provider => provider.GetRequiredService<MacOverlayWindows>());
        return services;
    }

    /// <summary>
    /// Completes the PATH of a program that was started from the Finder, the Dock or at sign-in. Those get
    /// only the folders of the system, so docker, trivy or an ssh of Homebrew would not be found, though a
    /// terminal finds them. Call this at the very start of the program.
    /// </summary>
    public static void CompleteSearchPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
        var current = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        Environment.SetEnvironmentVariable("PATH", CompleteSearchPath(current, home, Directory.Exists));
    }

    /// <summary>The PATH with the usual folders of developer tools behind it, those that exist and are missing.</summary>
    internal static string CompleteSearchPath(string current, string home, Func<string, bool> exists)
    {
        var folders = current.Split(':', StringSplitOptions.RemoveEmptyEntries).ToList();
        string[] candidates =
        [
            "/opt/homebrew/bin",
            "/opt/homebrew/sbin",
            "/usr/local/bin",
            "/usr/local/sbin",
            $"{home}/.orbstack/bin",
            $"{home}/.docker/bin",
            "/Applications/Docker.app/Contents/Resources/bin",
            $"{home}/.rd/bin",
            $"{home}/.local/bin",
            "/usr/bin",
            "/bin",
            "/usr/sbin",
            "/sbin",
        ];
        folders.AddRange(candidates.Where(folder => !folders.Contains(folder) && exists(folder)));
        return string.Join(':', folders);
    }
}

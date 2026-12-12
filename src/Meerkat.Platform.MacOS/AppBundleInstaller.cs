using System.ComponentModel;
using System.Diagnostics;

namespace Meerkat.Platform.MacOS;

/// <summary>What a program of the system answered.</summary>
public sealed record ToolResult(int ExitCode, string Output, string Error);

/// <summary>Runs a program of the system and waits for it.</summary>
public interface IToolRunner
{
    /// <exception cref="Win32Exception">The program could not be started.</exception>
    /// <exception cref="TimeoutException">The program did not end in time and was ended.</exception>
    ToolResult Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout);
}

public sealed class SystemToolRunner : IToolRunner
{
    public ToolResult Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        var startInfo = new ProcessStartInfo(fileName) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"'{fileName}' could not be started.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"'{fileName}' did not answer in time.");
        }

        return new ToolResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
}

/// <summary>
/// Puts the app of a new release in place of the one that runs. What it is given is the disk image
/// of the release, which Meerkat downloaded and checked against the published checksums. The app in
/// it is only taken when its signature is valid and from the same Developer ID team as the running
/// one: so what is installed is what the author signed, and the keychain goes on handing its
/// secrets to it without asking.
/// </summary>
/// <param name="bundlePath">The app the program runs from, such as /Applications/Meerkat.app; null outside one.</param>
/// <param name="canWrite">Tells whether a folder may be written to; defaults to asking the system.</param>
/// <param name="temporaryDirectory">Where the disk image is mounted; defaults to the temporary folder of the user.</param>
/// <param name="teamOf">Tells the team that signed an app; defaults to asking <c>codesign</c>.</param>
public sealed class AppBundleInstaller(
    string? bundlePath,
    IToolRunner tools,
    Func<string, bool>? canWrite = null,
    string? temporaryDirectory = null,
    Func<string, string?>? teamOf = null) : IUpdateInstaller
{
    private const string AsideSuffix = ".old";
    private const string IncomingSuffix = ".new";

    private static readonly TimeSpan Short = TimeSpan.FromSeconds(60);

    // Copying and checking an app of some hundred megabytes takes its time on a slow disk.
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(5);

    // Asked once: it starts a program, and the answer does not change while Meerkat runs.
    private readonly Lazy<string?> _team = new(() => bundlePath is null ? null : (teamOf ?? (app => TeamOf(tools, app)))(bundlePath));

    // Asked once as well. Where diskutil mounts disk images, hdiutil warns that its attach and
    // detach are deprecated, and the warning would stand in front of every reason it gives for a
    // failure. An older macOS has only hdiutil.
    private readonly Lazy<bool> _diskutilMountsImages = new(() => DiskutilMountsImages(tools));

    /// <summary>
    /// True for an app that is signed with a Developer ID, as a release is, in a folder the user may
    /// write to. A build from the source is signed ad hoc and has no team to compare with; an app in
    /// a folder of an administrator is handed its download instead.
    /// </summary>
    public bool IsSupported =>
        bundlePath is not null
        && _team.Value is not null
        && Path.GetDirectoryName(bundlePath) is { } folder
        && (canWrite ?? CanWrite)(folder);

    public bool InstallsRelease => true;

    public static AppBundleInstaller ForCurrentProcess() => new(MacApplication.BundlePath, new SystemToolRunner());

    /// <summary>The team a Developer ID signature of the app names; null for an app that is not signed, or signed ad hoc.</summary>
    public static string? TeamOf(IToolRunner tools, string appPath)
    {
        try
        {
            // codesign writes what it knows about a signature to its error stream.
            var shown = tools.Run("/usr/bin/codesign", ["--display", "--verbose=2", appPath], Short);
            if (shown.ExitCode != 0)
            {
                return null;
            }

            const string Key = "TeamIdentifier=";
            var team = shown.Error.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith(Key, StringComparison.Ordinal))?[Key.Length..];
            return team is { Length: > 0 } && team != "not set" ? team : null;
        }
        catch (Exception exception) when (exception is Win32Exception or TimeoutException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <param name="stagedPath">The disk image of the new release.</param>
    public void Install(string stagedPath)
    {
        if (!IsSupported || bundlePath is null)
        {
            throw new InvalidOperationException("This copy of Meerkat does not replace itself.");
        }

        var mount = Path.Combine(temporaryDirectory ?? Path.GetTempPath(), "meerkat-update-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(mount);
        try
        {
            // In here as well, so that the folder is removed again when the image cannot be opened.
            Require(Attach(stagedPath, mount), "The disk image could not be opened");
            var incoming = Path.Combine(mount, Path.GetFileName(bundlePath));
            if (!Directory.Exists(incoming))
            {
                throw new InvalidOperationException($"The disk image holds no {Path.GetFileName(bundlePath)}.");
            }

            Require(tools.Run("/usr/bin/codesign", ["--verify", "--deep", "--strict", incoming], Long), "The signature of the new app is not valid");
            var team = (teamOf ?? (app => TeamOf(tools, app)))(incoming);
            if (team is null || team != _team.Value)
            {
                throw new InvalidOperationException($"The new app is signed by {team ?? "nobody"}, the one that runs by {_team.Value}. It was not installed.");
            }

            Swap(bundlePath, incoming);
        }
        finally
        {
            Detach(mount);
        }
    }

    public void RemoveLeftovers()
    {
        if (bundlePath is null)
        {
            return;
        }

        foreach (var leftover in new[] { Aside(bundlePath), Incoming(bundlePath) })
        {
            try
            {
                if (Directory.Exists(leftover))
                {
                    Directory.Delete(leftover, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Still in use, or not ours to remove: the next start tries again.
            }
        }
    }

    // Hidden, beside the app, so that both lie on one volume and a move is a rename.
    private static string Aside(string bundle) => Path.Combine(Path.GetDirectoryName(bundle)!, "." + Path.GetFileName(bundle) + AsideSuffix);

    private static string Incoming(string bundle) => Path.Combine(Path.GetDirectoryName(bundle)!, "." + Path.GetFileName(bundle) + IncomingSuffix);

    private static bool CanWrite(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, ".meerkat-write-" + Guid.NewGuid().ToString("N")[..8]);
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool DiskutilMountsImages(IToolRunner tools)
    {
        try
        {
            return tools.Run("/usr/sbin/diskutil", ["image", "attach", "--help"], Short).ExitCode == 0;
        }
        catch (Exception exception) when (exception is Win32Exception or TimeoutException or InvalidOperationException)
        {
            return false;
        }
    }

    private static void Require(ToolResult result, string what)
    {
        if (result.ExitCode != 0)
        {
            var said = (result.Error.Trim().Length > 0 ? result.Error : result.Output).Trim();
            throw new InvalidOperationException(said.Length > 0 ? $"{what}: {said}" : $"{what}.");
        }
    }

    /// <summary>
    /// Copies the new app beside the old one, moves the old one aside and the new one into its place.
    /// The app that runs goes on running from where it was moved to; it is removed at the next start.
    /// If the new one cannot be put in place, the old one is put back.
    /// </summary>
    private void Swap(string bundle, string incoming)
    {
        var copy = Incoming(bundle);
        var aside = Aside(bundle);
        foreach (var leftover in new[] { copy, aside })
        {
            if (Directory.Exists(leftover))
            {
                Directory.Delete(leftover, recursive: true);
            }
        }

        try
        {
            // ditto keeps what makes a bundle a signed app: links, attributes and the rights of its files.
            Require(tools.Run("/usr/bin/ditto", [incoming, copy], Long), "The new app could not be copied");
            Directory.Move(bundle, aside);
            try
            {
                Directory.Move(copy, bundle);
            }
            catch
            {
                Directory.Move(aside, bundle);
                throw;
            }
        }
        catch
        {
            if (Directory.Exists(copy))
            {
                Directory.Delete(copy, recursive: true);
            }

            throw;
        }
    }

    private void Detach(string mount)
    {
        try
        {
            if (Eject(mount, force: false).ExitCode != 0)
            {
                Eject(mount, force: true);
            }

            if (Directory.Exists(mount))
            {
                Directory.Delete(mount);
            }
        }
        catch (Exception exception) when (exception is Win32Exception or TimeoutException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // The image stays mounted until the user signs out; nothing of the update depends on it.
        }
    }

    private ToolResult Attach(string image, string mount) => _diskutilMountsImages.Value
        ? tools.Run("/usr/sbin/diskutil", ["image", "attach", "--readOnly", "--nobrowse", "--mountPoint", mount, image], Long)
        : tools.Run("/usr/bin/hdiutil", ["attach", "-nobrowse", "-readonly", "-noautoopen", "-mountpoint", mount, image], Long);

    private ToolResult Eject(string mount, bool force) => _diskutilMountsImages.Value
        ? tools.Run("/usr/sbin/diskutil", force ? ["eject", "force", mount] : ["eject", mount], Short)
        : tools.Run("/usr/bin/hdiutil", force ? ["detach", "-force", mount] : ["detach", mount], Short);
}

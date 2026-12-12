using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;

namespace Meerkat.Platform.Windows;

/// <summary>
/// Updates a single-file application in place. Windows does not allow overwriting a running executable,
/// but it allows renaming it, so the old file is moved aside and deleted on the next start.
/// </summary>
/// <param name="runElevated">
/// Starts the installed program with administrator rights and the given arguments, waits for it and
/// returns its exit code. Defaults to asking Windows for those rights.
/// </param>
/// <param name="canWrite">Tells whether a folder may be written to; defaults to trying it.</param>
public sealed class ExecutableSwapInstaller(
    string? executablePath,
    bool isSingleFile,
    Func<string, IReadOnlyList<string>, int>? runElevated = null,
    Func<string, bool>? canWrite = null) : IUpdateInstaller
{
    /// <summary>First argument of the program when it is started only to put an update in place.</summary>
    public const string InstallArgument = "--install-update";

    private const string BackupSuffix = ".old";
    private const string IncomingSuffix = ".new";

    // What Windows reports when the user answers its question for administrator rights with "No".
    private const int ElevationDeclined = 1223;

    public bool IsSupported => isSingleFile && executablePath is not null;

    public bool NeedsAdministrator =>
        IsSupported && Path.GetDirectoryName(executablePath) is { } directory && !(canWrite ?? CanWrite)(directory);

    public static ExecutableSwapInstaller ForCurrentProcess()
    {
        // Asked of the program and not of its folder: a Meerkat.dll that was left there, by a build from
        // the source that was once copied into it, says nothing about the program that runs.
#pragma warning disable IL3000 // That the location is empty in a single file is what is asked here.
        var location = (Assembly.GetEntryAssembly() ?? typeof(ExecutableSwapInstaller).Assembly).Location;
#pragma warning restore IL3000
        return new ExecutableSwapInstaller(Environment.ProcessPath, IsSingleFile(location));
    }

    /// <summary>
    /// True for a program that was published as a single file: its assemblies are inside the executable
    /// and so have no location on disk.
    /// </summary>
    internal static bool IsSingleFile(string? assemblyLocation) => string.IsNullOrEmpty(assemblyLocation);

    /// <summary>
    /// Does the work of a program that was started with administrator rights only to put an update in
    /// place. Call this at the very start of the program.
    /// </summary>
    /// <param name="executablePath">The program to replace, which is the one that is running.</param>
    /// <param name="writeVerifiedExecutable">
    /// Writes the new executable to the file it is given, which lies next to the program, or fails. It has to
    /// find and judge the download by itself.
    /// </param>
    /// <returns>Null if the program was started for something else; otherwise the exit code to end with.</returns>
    public static int? TryRunElevatedInstall(IReadOnlyList<string> arguments, string? executablePath, Action<string> writeVerifiedExecutable)
    {
        if (arguments.Count == 0 || arguments[0] != InstallArgument)
        {
            return null;
        }

        // Any program of the user can start this one with administrator rights, and Windows asks for them the
        // same way whoever started it. So what to install is nothing the command line may say: a start that
        // names a file, as versions up to 2.6.0 did it, is refused.
        if (arguments.Count != 1 || executablePath is null)
        {
            return 1;
        }

        try
        {
            Swap(executablePath, writeVerifiedExecutable);
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return 1;
        }
    }

    public void Install(string stagedExecutablePath)
    {
        if (!IsSupported || executablePath is null)
        {
            throw new InvalidOperationException("This build cannot update itself.");
        }

        if (!NeedsAdministrator)
        {
            Swap(executablePath, incomingPath => File.Copy(stagedExecutablePath, incomingPath, overwrite: true));
            return;
        }

        // The installed program does the swap, not the download: what runs with administrator rights is a
        // file only administrators can change. It is not told what to install, see TryRunElevatedInstall.
        int exitCode;
        try
        {
            exitCode = (runElevated ?? RunElevated)(executablePath, [InstallArgument]);
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ElevationDeclined)
        {
            throw new InvalidOperationException("Administrator rights are needed for the folder Meerkat is in, and they were not granted.");
        }

        if (exitCode != 0)
        {
            throw new InvalidOperationException("The new version could not be put in place, even with administrator rights.");
        }
    }

    public void RemoveLeftovers()
    {
        if (executablePath is null)
        {
            return;
        }

        try
        {
            File.Delete(executablePath + BackupSuffix);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The previous version may still be shutting down, or the folder needs an administrator, who
            // clears the file away with the next update.
        }
    }

    /// <param name="writeIncoming">Writes the new executable to the file it is given, next to the installed one.</param>
    private static void Swap(string executablePath, Action<string> writeIncoming)
    {
        var incomingPath = executablePath + IncomingSuffix;
        var backupPath = executablePath + BackupSuffix;
        try
        {
            writeIncoming(incomingPath);
            File.Delete(backupPath);
            File.Move(executablePath, backupPath);
            try
            {
                File.Move(incomingPath, executablePath);
            }
            catch
            {
                // Without the rollback a failed move would leave no executable behind.
                File.Move(backupPath, executablePath);
                throw;
            }
        }
        finally
        {
            File.Delete(incomingPath);
        }
    }

    private static int RunElevated(string fileName, IReadOnlyList<string> arguments)
    {
        // "runas" is what makes Windows ask for administrator rights; it needs the shell to start the program.
        var startInfo = new ProcessStartInfo(fileName) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The program could not be started with administrator rights.");
        process.WaitForExit();
        return process.ExitCode;
    }

    private static bool CanWrite(string directory)
    {
        var probe = Path.Combine(directory, $".meerkat-{Guid.NewGuid():N}.tmp");
        try
        {
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

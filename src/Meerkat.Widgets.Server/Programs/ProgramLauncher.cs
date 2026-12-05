using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Meerkat.Widgets.Server.Programs;

/// <param name="ErrorTail">The last lines the program wrote to its error output; empty if it wrote none.</param>
public sealed record ProgramExit(int ExitCode, string ErrorTail);

public interface IProgramLauncher
{
    /// <summary>
    /// Starts a program of the user, without a shell: every argument arrives as it is, except that a leading "~"
    /// stands for the home folder. The returned task ends when the program does, which may take long.
    /// The program goes on when Meerkat quits.
    /// </summary>
    /// <exception cref="Exception">The program could not be started.</exception>
    Task<ProgramExit> Start(string program, IReadOnlyList<string> arguments);
}

/// <param name="home">The user's home folder, where programs are started.</param>
/// <param name="searchPath">The PATH of Meerkat.</param>
/// <param name="logDirectory">Where the error output of a running program is collected, on Linux.</param>
public sealed partial class ProgramLauncher(string? home = null, string? searchPath = null, string? logDirectory = null) : IProgramLauncher
{
    private const int ErrorLines = 5;
    private const int MaxLineLength = 300;
    private const int ReadFromTheEnd = 8192;

    private readonly string _home = home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private readonly string _searchPath = searchPath ?? Environment.GetEnvironmentVariable("PATH") ?? string.Empty;

    public Task<ProgramExit> Start(string program, IReadOnlyList<string> arguments)
    {
        var name = ExpandHome(program.Trim(), _home);
        if (name.Length == 0)
        {
            throw new ArgumentException("No program is given.");
        }

        string[] expanded = [.. arguments.Select(argument => ExpandHome(argument ?? string.Empty, _home))];
        return OperatingSystem.IsLinux() ? StartOnLinux(name, expanded) : StartElsewhere(name, expanded);
    }

    /// <summary>"~" and "~/..." stand for the home folder, as in a shell; nothing else is expanded.</summary>
    public static string ExpandHome(string text, string home) =>
        text == "~" ? home
        : text.StartsWith("~/", StringComparison.Ordinal) ? $"{home.TrimEnd('/')}{text[1..]}"
        : text;

    /// <summary>
    /// The PATH a program gets. Started by the desktop at sign-in, Meerkat may lack the folders that a
    /// shell would add, which the program or the tools it calls are likely to be in.
    /// </summary>
    public static string ExtendSearchPath(string searchPath, string home)
    {
        var folders = searchPath.Split(':', StringSplitOptions.RemoveEmptyEntries).ToList();
        var ownPrograms = $"{home.TrimEnd('/')}/.local/bin";
        if (!folders.Contains(ownPrograms))
        {
            folders.Insert(0, ownPrograms);
        }

        string[] usual = ["/usr/local/bin", "/usr/bin", "/bin", "/snap/bin"];
        folders.AddRange(usual.Where(folder => !folders.Contains(folder)));
        return string.Join(':', folders);
    }

    // Not through Process: it can only hand over pipes, and a program writing to a pipe of Meerkat would be
    // ended by it once Meerkat has quit. The error output goes into a file instead.
    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private Task<ProgramExit> StartOnLinux(string program, IReadOnlyList<string> arguments)
    {
        var path = ExtendSearchPath(_searchPath, _home);
        var file = program.Contains('/')
            ? Path.Combine(_home, program)
            : path.Split(':')
                .Where(Path.IsPathRooted)
                .Select(folder => Path.Combine(folder, program))
                .FirstOrDefault(IsExecutable)
                ?? throw new FileNotFoundException($"'{program}' was not found.");

        var environment = Environment.GetEnvironmentVariables()
            .Cast<DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value ?? string.Empty);
        environment["PATH"] = path;

        var folder = logDirectory
            ?? (Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime && Directory.Exists(runtime)
                ? runtime
                : Path.GetTempPath());
        var errorFile = Path.Combine(folder, $"meerkat-program-{Guid.NewGuid():N}.log");

        Task<int> exit;
        try
        {
            exit = LinuxSpawn.Start(file, [program, .. arguments], environment, _home, errorFile);
        }
        catch (Win32Exception exception)
        {
            File.Delete(errorFile);
            throw new Win32Exception(exception.NativeErrorCode, $"'{file}': {exception.Message}");
        }

        return FollowAsync(exit, errorFile);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static bool IsExecutable(string file) =>
        File.Exists(file)
        && (File.GetUnixFileMode(file) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;

    private static async Task<ProgramExit> FollowAsync(Task<int> exit, string errorFile)
    {
        var exitCode = await exit.ConfigureAwait(false);
        try
        {
            using var stream = new FileStream(errorFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(Math.Max(0, stream.Length - ReadFromTheEnd), SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var tail = Tail(await reader.ReadToEndAsync().ConfigureAwait(false));
            File.Delete(errorFile);
            return new ProgramExit(exitCode, tail);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // How the program ended matters more than what it said.
            return new ProgramExit(exitCode, string.Empty);
        }
    }

    // Where Meerkat quitting does not end a program that writes into a pipe of it, as on Windows.
    private Task<ProgramExit> StartElsewhere(string program, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            WorkingDirectory = _home,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return FollowAsync(Process.Start(startInfo) ?? throw new InvalidOperationException($"'{program}' could not be started."));
    }

    private static async Task<ProgramExit> FollowAsync(Process started)
    {
        using var process = started;
        var lines = new Queue<string>();
        while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            lines.Enqueue(line);
            if (lines.Count > ErrorLines)
            {
                lines.Dequeue();
            }
        }

        await process.WaitForExitAsync().ConfigureAwait(false);
        return new ProgramExit(process.ExitCode, Tail(string.Join('\n', lines)));
    }

    private static string Tail(string output) => string.Join('\n', TerminalCodes().Replace(output, string.Empty)
        .Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
        .Select(line => line.TrimEnd())
        .Where(line => line.Length > 0)
        .TakeLast(ErrorLines)
        .Select(line => line.Length > MaxLineLength ? line[..MaxLineLength] + "…" : line));

    // Colors and cursor movements, which scripts write for a terminal.
    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex TerminalCodes();
}

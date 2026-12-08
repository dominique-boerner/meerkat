using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Channels;

namespace Meerkat.Ssh;

/// <summary>
/// Uses the OpenSSH client of the system, on Windows the one that ships with it. That way the user's ~/.ssh/config,
/// the SSH agent and known_hosts apply exactly as they do in a terminal, and host key checking is done by OpenSSH itself.
/// </summary>
/// <param name="passwordHelperPath">
/// Program that ssh starts to ask for a password; it must call <see cref="TryAnswerPasswordPrompt"/> first thing.
/// Defaults to the running executable.
/// </param>
public sealed class OpenSshClient(string? passwordHelperPath = null) : ISshClient
{
    /// <summary>Carries the password from this process to the helper that ssh starts.</summary>
    public const string PasswordEnvironmentVariable = "MEERKAT_SSH_PASSWORD";

    /// <summary>Tells the helper whose prompt the password is the answer to, as "user@host" in the words of ssh.</summary>
    internal const string PromptEnvironmentVariable = "MEERKAT_SSH_PASSWORD_FOR";

    private const int HelperRefused = 1;
    private const int DefaultPort = 22;
    private const int ConnectTimeoutSeconds = 8;
    private const int StreamBufferedLines = 1000;

    private static readonly string SshExecutable = OperatingSystem.IsWindows() ? "ssh.exe" : "ssh";
    private static readonly string KeygenExecutable = OperatingSystem.IsWindows() ? "ssh-keygen.exe" : "ssh-keygen";

    // Upper bound for a whole call, in case the connection stalls after it was established.
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Asks the user whether a key seen for the first time is to be trusted. Without anybody to ask,
    /// <see cref="HostKeyPolicy.AcceptNew"/> accepts nothing.
    /// </summary>
    internal Func<HostKeyOffer, CancellationToken, Task<bool>>? ConfirmHostKey { get; init; }

    /// <summary>The file a confirmed key is added to.</summary>
    internal string KnownHostsPath { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "known_hosts");

    /// <summary>Runs a program to its end; replaced in tests.</summary>
    internal Func<string, IReadOnlyList<string>, IReadOnlyDictionary<string, string>, CancellationToken, Task<SshResult>> RunProgram { get; init; } =
        RunProcessAsync;

    /// <summary>
    /// ssh has no option to pass a password. Instead it starts a helper program and reads the password from
    /// its output; Meerkat uses its own executable as that helper. Call this at the very start of the program:
    /// it returns true if the process was started as helper and has done its job, so it should exit right away.
    /// </summary>
    public static bool TryAnswerPasswordPrompt() =>
        AnswerPasswordPrompt([.. Environment.GetCommandLineArgs().Skip(1)]) is not null;

    /// <summary>
    /// What <see cref="TryAnswerPasswordPrompt"/> does, for a program that hands on how it went: null if the
    /// process was not started as helper, and otherwise the exit code to end with.
    /// </summary>
    /// <param name="arguments">The arguments of the program; ssh passes its prompt as the first one.</param>
    internal static int? AnswerPasswordPrompt(IReadOnlyList<string> arguments)
    {
        using var output = Console.OpenStandardOutput();
        return AnswerPasswordPrompt(arguments, Environment.GetEnvironmentVariable, output);
    }

    internal static int? AnswerPasswordPrompt(IReadOnlyList<string> arguments, Func<string, string?> environment, Stream output)
    {
        if (environment(PasswordEnvironmentVariable) is not { } password)
        {
            return null;
        }

        // Every ssh that the one of Meerkat starts inherits the helper, such as the one a ProxyJump runs
        // towards a host on the way. That host is not to get the password of the target, and neither is a
        // question about a host key or a passphrase: without an answer ssh gives up on signing in that way.
        if (!IsPromptOf(environment(PromptEnvironmentVariable), arguments.Count > 0 ? arguments[0] : string.Empty))
        {
            return HelperRefused;
        }

        // Written as UTF-8 bytes: Console.Out would use the console code page and garble anything beyond ASCII,
        // while the host compares the password byte by byte.
        output.Write(Encoding.UTF8.GetBytes(password + "\n"));
        output.Flush();
        return 0;
    }

    /// <summary>
    /// Whether ssh asks on behalf of the given "user@host". It words the question for a password itself, and
    /// puts the name in brackets before a question the host worded. A prompt without a name, as ssh before 8.5
    /// shows the latter, could be from anybody.
    /// </summary>
    private static bool IsPromptOf(string? signInName, string prompt) =>
        signInName is { Length: > 0 }
        && (prompt.TrimEnd() == $"{signInName}'s password:" || prompt.StartsWith($"({signInName}) ", StringComparison.Ordinal));

    public static IReadOnlyList<string> BuildArguments(SshTarget target, HostKeyPolicy policy, string? command)
    {
        target.Validate();
        var arguments = new List<string>();
        var usesPassword = target.Authentication == SshAuthentication.Password;

        if (command is not null)
        {
            if (usesPassword)
            {
                // One attempt only: repeating a wrong password could lock the account on the host.
                arguments.AddRange(["-o", "PreferredAuthentications=password,keyboard-interactive"]);
                arguments.AddRange(["-o", "PubkeyAuthentication=no", "-o", "NumberOfPasswordPrompts=1"]);
            }
            else
            {
                // Never wait for a password or a confirmation nobody can answer.
                arguments.AddRange(["-o", "BatchMode=yes"]);
            }

            arguments.AddRange(["-o", $"ConnectTimeout={ConnectTimeoutSeconds}"]);
            arguments.AddRange(["-o", "ServerAliveInterval=5", "-o", "ServerAliveCountMax=2"]);
            arguments.AddRange(["-o", $"StrictHostKeyChecking={(policy == HostKeyPolicy.AcceptNew ? "accept-new" : "yes")}"]);

            // Nobody watches these runs: what ~/.ssh/config forwards to a machine, such as the agent, is meant for
            // a session of the user and would be handed over with every check.
            arguments.AddRange(["-o", "ForwardAgent=no", "-o", "ForwardX11=no", "-o", "ClearAllForwardings=yes"]);
        }

        if (target.Port is { } port)
        {
            arguments.AddRange(["-p", port.ToString()]);
        }

        if (target.User is { Length: > 0 } user)
        {
            arguments.AddRange(["-l", user]);
        }

        if (target.Authentication == SshAuthentication.KeyFile && target.KeyFile is { Length: > 0 } keyFile)
        {
            // Without IdentitiesOnly the agent's keys would be tried first and could exhaust the server's attempts.
            arguments.AddRange(["-i", keyFile, "-o", "IdentitiesOnly=yes"]);
        }

        if (command is null)
        {
            arguments.Add(target.Address);
        }
        else
        {
            // ssh goes on reading options after the host, so a command that starts with a dash would be one.
            arguments.AddRange(["--", target.Address, command]);
        }

        return arguments;
    }

    /// <summary>Environment that lets ssh obtain the password without a terminal; empty for other sign-in methods.</summary>
    public static IReadOnlyDictionary<string, string> BuildEnvironment(SshTarget target, string? helperPath)
    {
        if (target.Authentication != SshAuthentication.Password)
        {
            return new Dictionary<string, string>();
        }

        if (string.IsNullOrEmpty(target.Password))
        {
            throw new ArgumentException("No password is stored for this host. Enter it in the settings.");
        }

        return new Dictionary<string, string>
        {
            ["SSH_ASKPASS"] = helperPath ?? throw new InvalidOperationException("The password helper program is unknown."),

            // Without "force" ssh only uses the helper when it has no terminal, which is not guaranteed here.
            ["SSH_ASKPASS_REQUIRE"] = "force",
            [PasswordEnvironmentVariable] = target.Password,
        };
    }

    public async Task<SshResult> RunAsync(SshTarget target, string command, HostKeyPolicy policy, CancellationToken cancellationToken)
    {
        // ssh is never told to accept a key by itself: the first attempt is strict whatever the policy, and
        // reaches every known host without a question.
        var environment = await BuildSignInEnvironmentAsync(target, cancellationToken).ConfigureAwait(false);
        var result = await RunStrictAsync(target, command, environment, cancellationToken).ConfigureAwait(false);
        var failure = result.ExitCode == SshFailure.ConnectionFailedExitCode ? SshFailure.Classify(result.Error).Kind : (SshFailureKind?)null;
        var isNew = failure == SshFailureKind.HostKeyUnknown && policy != HostKeyPolicy.Strict;
        var isChanged = failure == SshFailureKind.HostKeyChanged && policy == HostKeyPolicy.ReplaceChanged;
        if ((isNew || isChanged) && await TrustHostAsync(target, replacesTrustedKey: isChanged, cancellationToken).ConfigureAwait(false))
        {
            result = await RunStrictAsync(target, command, environment, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Arguments that make ssh note the key a host presents in a file of its own, without signing in.
    /// The connection otherwise follows ~/.ssh/config, so it reaches what a real one would reach. What ssh
    /// notes is one line under the plain name of the host, whatever the configuration says about that.
    /// </summary>
    internal static IReadOnlyList<string> BuildKeyScanArguments(SshTarget target, string knownHostsFile)
    {
        target.Validate();

        // Quoted, as the folder of the user may have a space in its name; ssh takes forward slashes everywhere.
        var file = $"\"{knownHostsFile.Replace('\\', '/')}\"";
        var arguments = new List<string>
        {
            "-o", "BatchMode=yes",
            "-o", $"ConnectTimeout={ConnectTimeoutSeconds}",
            "-o", "StrictHostKeyChecking=accept-new",
            "-o", $"UserKnownHostsFile={file}",
            "-o", $"GlobalKnownHostsFile={file}",
            "-o", "UpdateHostKeys=no",
            "-o", "HashKnownHosts=no",
            "-o", "CheckHostIP=no",
            "-o", "ControlPath=none",
            "-o", "PreferredAuthentications=none",
            "-o", "PubkeyAuthentication=no",
            "-o", "PasswordAuthentication=no",
            "-o", "KbdInteractiveAuthentication=no",
            "-o", "ForwardAgent=no",
            "-o", "ClearAllForwardings=yes",
            "-o", "PermitLocalCommand=no",
        };
        if (target.Port is { } port)
        {
            arguments.AddRange(["-p", port.ToString()]);
        }

        if (target.User is { Length: > 0 } user)
        {
            arguments.AddRange(["-l", user]);
        }

        arguments.AddRange([target.Address, "exit"]);
        return arguments;
    }

    /// <summary>Arguments that make ssh print what it would connect to for a target, without connecting.</summary>
    internal static IReadOnlyList<string> BuildLookupArguments(SshTarget target)
    {
        target.Validate();
        var arguments = new List<string> { "-G" };
        if (target.Port is { } port)
        {
            arguments.AddRange(["-p", port.ToString()]);
        }

        if (target.User is { Length: > 0 } user)
        {
            arguments.AddRange(["-l", user]);
        }

        arguments.Add(target.Address);
        return arguments;
    }

    private Task<SshResult> RunStrictAsync(
        SshTarget target,
        string command,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken) =>
        RunProgram(SshExecutable, BuildArguments(target, HostKeyPolicy.Strict, command), environment, cancellationToken);

    /// <summary>
    /// The environment of a run. With a password it also names whose prompt the helper may answer: ssh words
    /// its prompt with the host it makes of the target, so ssh is asked for that first.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, string>> BuildSignInEnvironmentAsync(SshTarget target, CancellationToken cancellationToken)
    {
        var environment = BuildEnvironment(target, passwordHelperPath ?? Environment.ProcessPath);
        if (environment.Count == 0)
        {
            return environment;
        }

        // Asked without the password. Where ssh does not say, the helper is told no name and answers nothing.
        var lookup = await RunProgram(SshExecutable, BuildLookupArguments(target), new Dictionary<string, string>(), cancellationToken)
            .ConfigureAwait(false);
        return SshDestination.Read(lookup.Output) is { } destination
            ? new Dictionary<string, string>(environment) { [PromptEnvironmentVariable] = destination.SignInName }
            : environment;
    }

    /// <summary>
    /// Shows the user the key of a host and adds it to known_hosts once confirmed. What is added is the very
    /// key that was shown: a host that presents another one right afterwards is refused.
    /// </summary>
    /// <param name="replacesTrustedKey">
    /// known_hosts has another key for the host. It is taken out only after the user confirmed the new one, so
    /// that a "no" leaves the host as protected as it was.
    /// </param>
    private async Task<bool> TrustHostAsync(SshTarget target, bool replacesTrustedKey, CancellationToken cancellationToken)
    {
        if (ConfirmHostKey is not { } confirm)
        {
            return false;
        }

        var nothing = new Dictionary<string, string>();
        var lookup = await RunProgram(SshExecutable, BuildLookupArguments(target), nothing, cancellationToken).ConfigureAwait(false);
        if (SshDestination.Read(lookup.Output) is not { } destination)
        {
            return false;
        }

        // A folder the system makes for this user alone. The temporary folder itself is shared by all users
        // of a Linux computer, and there somebody else could put a file under the name before ssh does.
        var folder = Directory.CreateTempSubdirectory("meerkat-hostkey-");
        HostKeyOffer? offer;
        try
        {
            // Signing in fails on purpose, so the exit code says nothing; the key in the file does. No
            // password is handed over, as the host is not trusted yet.
            var file = Path.Combine(folder.FullName, "known_hosts");
            await RunProgram(SshExecutable, BuildKeyScanArguments(target, file), nothing, cancellationToken).ConfigureAwait(false);
            var host = target.Port is { } port && port != DefaultPort ? $"{target.Address}, port {port}," : target.Address;
            offer = File.Exists(file) ? HostKeyOffer.Read(host, destination, File.ReadAllLines(file)) : null;
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        if (offer is null || !await confirm(offer with { ReplacesTrustedKey = replacesTrustedKey }, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        if (replacesTrustedKey)
        {
            // Where the old key cannot be taken out, the new one is not added: both would be trusted then.
            var removal = await RunProgram(KeygenExecutable, ["-R", destination.KnownHostsName, "-f", KnownHostsPath], nothing, cancellationToken)
                .ConfigureAwait(false);
            if (removal.ExitCode != 0)
            {
                return false;
            }
        }

        AddKnownHost(offer.Entries);
        return true;
    }

    private void AddKnownHost(IReadOnlyList<string> entries)
    {
        var directory = Path.GetDirectoryName(KnownHostsPath)!;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var existing = File.Exists(KnownHostsPath) ? File.ReadAllText(KnownHostsPath) : string.Empty;
        var separator = existing.Length == 0 || existing.EndsWith('\n') ? string.Empty : "\n";
        File.AppendAllText(KnownHostsPath, separator + string.Concat(entries.Select(entry => entry + "\n")));
    }

    public async IAsyncEnumerable<SshOutputLine> StreamAsync(
        SshTarget target,
        string command,
        HostKeyPolicy policy,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (policy != HostKeyPolicy.Strict)
        {
            // Whether the key is to be trusted is settled first, as for a single command.
            await RunAsync(target, "exit", policy, cancellationToken).ConfigureAwait(false);
        }

        using var process = Start(
            SshExecutable,
            BuildArguments(target, HostKeyPolicy.Strict, command),
            await BuildSignInEnvironmentAsync(target, cancellationToken).ConfigureAwait(false),
            createWindow: false);

        // Bounded so a very chatty command is slowed down instead of growing memory without limit.
        var channel = Channel.CreateBounded<SshOutputLine>(StreamBufferedLines);
        var pumps = Task.WhenAll(
            PumpAsync(process.StandardOutput, isError: false, channel.Writer, cancellationToken),
            PumpAsync(process.StandardError, isError: true, channel.Writer, cancellationToken));
        _ = pumps.ContinueWith(
            task => channel.Writer.TryComplete(task.Exception?.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        try
        {
            await foreach (var line in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return line;
            }
        }
        finally
        {
            // Ending the local process closes the connection, which ends the command on the host.
            KillIfRunning(process);
        }
    }

    public async Task ForgetHostKeyAsync(SshTarget target, CancellationToken cancellationToken)
    {
        target.Validate();

        // known_hosts lists a host on a non-standard port as "[host]:port".
        var entry = target.Port is { } port && port != DefaultPort ? $"[{target.Address}]:{port}" : target.Address;
        await RunProgram(KeygenExecutable, ["-R", entry], new Dictionary<string, string>(), cancellationToken).ConfigureAwait(false);
    }

    public void OpenTerminal(SshTarget target)
    {
        // An interactive session asks for the password itself, so none is handed over.
        var sshArguments = BuildArguments(target, HostKeyPolicy.Strict, command: null);
        if (OperatingSystem.IsMacOS())
        {
            OpenMacTerminal(sshArguments);
            return;
        }

        OpenFirst(
            TerminalCommands(sshArguments, OperatingSystem.IsWindows()),
            (fileName, arguments) => Start(fileName, arguments, new Dictionary<string, string>(), createWindow: true));
    }

    /// <summary>The programs that can show an interactive session, the preferred one first.</summary>
    internal static IReadOnlyList<(string FileName, IReadOnlyList<string> Arguments)> TerminalCommands(
        IReadOnlyList<string> sshArguments,
        bool isWindows)
    {
        if (isWindows)
        {
            // Windows Terminal is not installed everywhere; a plain console window does the job too.
            return [("wt.exe", [SshExecutable, .. sshArguments]), (SshExecutable, sshArguments)];
        }

        // Terminals of Linux close with their program, which would take the reason of a failed connection with
        // them. The shell waits after a failure, as Windows Terminal does. ssh and its arguments are handed to it
        // as separate parameters, so the shell never reads them as part of its script.
        const string KeepOpenAfterFailure = "\"$@\" || { printf '\\nPress Enter to close. '; read -r _; }";
        string[] session = ["sh", "-c", KeepOpenAfterFailure, "sh", SshExecutable, .. sshArguments];
        return
        [
            ("konsole", ["-e", .. session]),
            ("x-terminal-emulator", ["-e", .. session]),
            ("gnome-terminal", ["--", .. session]),
            ("xterm", ["-e", .. session]),
        ];
    }

    /// <summary>
    /// The script that runs the session on macOS. Opened, it goes to the app the user opens such scripts
    /// with, which is Terminal unless they chose iTerm or another; telling Terminal what to run directly
    /// would need the permission to control it. The script removes itself at once, and each argument is
    /// quoted, so the shell never reads one as part of the script.
    /// </summary>
    internal static string MacTerminalScript(IReadOnlyList<string> sshArguments) =>
        "#!/bin/sh\n"
        + "rm -f -- \"$0\"\n"
        + $"{string.Join(' ', new[] { SshExecutable }.Concat(sshArguments).Select(QuoteForShell))} || {{ printf '\\nPress Enter to close. '; read -r _; }}\n";

    internal static string QuoteForShell(string argument) => "'" + argument.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    [SupportedOSPlatform("macos")]
    private static void OpenMacTerminal(IReadOnlyList<string> sshArguments)
    {
        // In the temporary folder of the user, which only they can read.
        var script = Path.Combine(Path.GetTempPath(), $"meerkat-ssh-{Guid.NewGuid():N}.command");
        File.WriteAllText(script, MacTerminalScript(sshArguments));
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        using var opener = Start("/usr/bin/open", [script], new Dictionary<string, string>(), createWindow: true);
    }

    /// <summary>Starts the first of the commands whose program is there.</summary>
    internal static void OpenFirst(
        IReadOnlyList<(string FileName, IReadOnlyList<string> Arguments)> commands,
        Action<string, IReadOnlyList<string>> start)
    {
        for (var index = 0; index < commands.Count; index++)
        {
            try
            {
                start(commands[index].FileName, commands[index].Arguments);
                return;
            }
            catch (Win32Exception) when (index < commands.Count - 1)
            {
                // Not installed; the next one may be.
            }
        }
    }

    private static async Task<SshResult> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CallTimeout);

        var stopwatch = Stopwatch.StartNew();
        using var process = Start(fileName, arguments, environment, createWindow: false);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return new SshResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false), stopwatch.Elapsed);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new SshResult(-1, string.Empty, "The connection timed out.", stopwatch.Elapsed);
        }
        finally
        {
            KillIfRunning(process);
        }
    }

    private static async Task PumpAsync(StreamReader reader, bool isError, ChannelWriter<SshOutputLine> writer, CancellationToken cancellationToken)
    {
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            await writer.WriteAsync(new SshOutputLine(line, isError), cancellationToken).ConfigureAwait(false);
        }
    }

    private static Process Start(
        string fileName,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment,
        bool createWindow)
    {
        var startInfo = new ProcessStartInfo(ProgramPath.Resolve(fileName))
        {
            UseShellExecute = false,
            CreateNoWindow = !createWindow,
            RedirectStandardOutput = !createWindow,
            RedirectStandardError = !createWindow,
            RedirectStandardInput = !createWindow,
        };
        if (!createWindow)
        {
            startInfo.StandardOutputEncoding = Encoding.UTF8;
            startInfo.StandardErrorEncoding = Encoding.UTF8;
        }

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Process '{fileName}' could not be started.");
        if (!createWindow)
        {
            // Closed input makes ssh fail instead of hang should it ever try to ask something.
            process.StandardInput.Close();
        }

        return process;
    }

    private static void KillIfRunning(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // The process exited between the check and the kill; nothing left to clean up.
        }
    }
}

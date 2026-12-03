using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Meerkat.Widgets.Server.Programs;

/// <summary>
/// Starts a program with posix_spawn, which unlike <see cref="System.Diagnostics.Process"/> can send its output
/// to a file without a shell and give it a session of its own.
/// </summary>
[SupportedOSPlatform("linux")]
internal static class LinuxSpawn
{
    private const string Libc = "libc.so.6";

    // Values of <fcntl.h>, <spawn.h> and <signal.h>, the same on x86-64 and ARM64.
    private const int ReadOnly = 0;
    private const int WriteOnly = 1;
    private const int CreateNew = 64 | 128;
    private const uint OwnerReadWrite = 0x180;
    private const short Flags = 0x04 /* default signals */ | 0x08 /* signal mask */ | 0x80 /* new session */;
    private const int Interrupted = 4;

    // Larger than posix_spawn_file_actions_t, posix_spawnattr_t and sigset_t of any glibc.
    private const int StructureSize = 1024;

    // .NET ignores SIGPIPE, and a desktop may start Meerkat with others ignored; the program gets them as usual.
    private static readonly int[] DefaultSignals = [1, 2, 3, 13, 15, 17];

    /// <summary>
    /// Starts <paramref name="file"/> with no input, its output discarded and its errors written to
    /// <paramref name="errorFile"/>. The task yields the exit code, or 128 plus the number of the signal that
    /// ended the program.
    /// </summary>
    /// <exception cref="Win32Exception">The program could not be started.</exception>
    public static Task<int> Start(
        string file,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment,
        string workingDirectory,
        string errorFile)
    {
        var actions = Marshal.AllocHGlobal(StructureSize);
        var attributes = Marshal.AllocHGlobal(StructureSize);
        var signals = Marshal.AllocHGlobal(StructureSize);
        var argv = Strings(arguments);
        var envp = Strings([.. environment.Select(entry => $"{entry.Key}={entry.Value}")]);
        try
        {
            Check(posix_spawn_file_actions_init(actions));
            Check(posix_spawnattr_init(attributes));
            try
            {
                Check(posix_spawn_file_actions_addopen(actions, 0, "/dev/null", ReadOnly, 0));
                Check(posix_spawn_file_actions_addopen(actions, 1, "/dev/null", WriteOnly, 0));
                Check(posix_spawn_file_actions_addopen(actions, 2, errorFile, WriteOnly | CreateNew, OwnerReadWrite));
                Check(posix_spawn_file_actions_addchdir_np(actions, workingDirectory));
                try
                {
                    // Nothing Meerkat holds open is passed on; needs glibc 2.34.
                    Check(posix_spawn_file_actions_addclosefrom_np(actions, 3));
                }
                catch (EntryPointNotFoundException)
                {
                    // Older systems: what .NET opens is closed on start anyway.
                }

                Check(sigemptyset(signals));
                Check(posix_spawnattr_setsigmask(attributes, signals));
                foreach (var signal in DefaultSignals)
                {
                    Check(sigaddset(signals, signal));
                }

                Check(posix_spawnattr_setsigdefault(attributes, signals));
                Check(posix_spawnattr_setflags(attributes, Flags));
                Check(posix_spawn(out var processId, file, actions, attributes, argv, envp));
                return WaitFor(processId);
            }
            finally
            {
                _ = posix_spawn_file_actions_destroy(actions);
                _ = posix_spawnattr_destroy(attributes);
            }
        }
        finally
        {
            Array.ForEach(argv, Marshal.FreeCoTaskMem);
            Array.ForEach(envp, Marshal.FreeCoTaskMem);
            Marshal.FreeHGlobal(actions);
            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(signals);
        }
    }

    // A thread per program: it may run for many minutes, and there are only ever a few.
    private static Task<int> WaitFor(int processId)
    {
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            int result;
            int status;
            do
            {
                result = waitpid(processId, out status, 0);
            }
            while (result == -1 && Marshal.GetLastPInvokeError() == Interrupted);

            // Should somebody else have collected the program, nothing is known against it.
            var signal = status & 0x7F;
            exit.SetResult(result != processId ? 0 : signal == 0 ? (status >> 8) & 0xFF : 128 + signal);
        })
        {
            IsBackground = true,
            Name = "Meerkat program",
        }.Start();
        return exit.Task;
    }

    /// <summary>A list of C strings, ended by a null pointer.</summary>
    private static IntPtr[] Strings(IReadOnlyList<string> values) =>
        [.. values.Select(Marshal.StringToCoTaskMemUTF8), IntPtr.Zero];

    /// <summary>These functions return the error number itself.</summary>
    private static void Check(int error)
    {
        if (error != 0)
        {
            throw new Win32Exception(error);
        }
    }

    [DllImport(Libc)]
    private static extern int posix_spawn(
        out int processId, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr actions, IntPtr attributes, IntPtr[] arguments, IntPtr[] environment);

    [DllImport(Libc)]
    private static extern int posix_spawn_file_actions_init(IntPtr actions);

    [DllImport(Libc)]
    private static extern int posix_spawn_file_actions_destroy(IntPtr actions);

    [DllImport(Libc)]
    private static extern int posix_spawn_file_actions_addopen(
        IntPtr actions, int descriptor, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mode);

    [DllImport(Libc)]
    private static extern int posix_spawn_file_actions_addchdir_np(IntPtr actions, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    [DllImport(Libc)]
    private static extern int posix_spawn_file_actions_addclosefrom_np(IntPtr actions, int from);

    [DllImport(Libc)]
    private static extern int posix_spawnattr_init(IntPtr attributes);

    [DllImport(Libc)]
    private static extern int posix_spawnattr_destroy(IntPtr attributes);

    [DllImport(Libc)]
    private static extern int posix_spawnattr_setflags(IntPtr attributes, short flags);

    [DllImport(Libc)]
    private static extern int posix_spawnattr_setsigdefault(IntPtr attributes, IntPtr signals);

    [DllImport(Libc)]
    private static extern int posix_spawnattr_setsigmask(IntPtr attributes, IntPtr signals);

    [DllImport(Libc)]
    private static extern int sigemptyset(IntPtr signals);

    [DllImport(Libc)]
    private static extern int sigaddset(IntPtr signals, int signal);

    [DllImport(Libc, SetLastError = true)]
    private static extern int waitpid(int processId, out int status, int options);
}

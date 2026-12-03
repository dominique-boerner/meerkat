using System.Net.Sockets;
using System.Text;

namespace Meerkat.Platform.Remote;

/// <summary>
/// Holds the place of the one running Meerkat of the user, and takes commands for it over a Unix socket. It
/// is what always works to control Meerkat, whatever the desktop offers for global hotkeys.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string Accepted = "ok";
    private const int MaximumLineLength = 64;

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    private readonly FileStream _lock;
    private readonly Socket _listener;
    private readonly string _socketPath;
    private readonly CancellationTokenSource _stopped = new();
    private bool _isListening;
    private bool _isDisposed;

    private SingleInstance(FileStream lockFile, Socket listener, string socketPath)
    {
        _lock = lockFile;
        _listener = listener;
        _socketPath = socketPath;
    }

    /// <summary>Takes the place of the running instance; null if another one has it.</summary>
    /// <exception cref="IOException">The socket cannot be created, for example because its path is too long.</exception>
    public static SingleInstance? TryAcquire(string socketPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(socketPath))!;
        if (!Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        FileStream lockFile;
        try
        {
            // The lock goes with the process, however it ends; the socket file may be left behind.
            lockFile = new FileStream(socketPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }

        Socket? listener = null;
        try
        {
            File.Delete(socketPath);
            listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            if (!OperatingSystem.IsWindows())
            {
                // Outside the runtime directory the folder need not keep others out.
                File.SetUnixFileMode(socketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            listener.Listen(8);
            return new SingleInstance(lockFile, listener, socketPath);
        }
        catch (Exception exception)
        {
            listener?.Dispose();
            lockFile.Dispose();
            throw new IOException($"The socket '{socketPath}' could not be created: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Starts to take commands. Those sent between <see cref="TryAcquire"/> and this call are waiting and are
    /// taken first.
    /// </summary>
    /// <param name="handler">Called on a thread of the pool; the shell has to hand over to its own.</param>
    /// <param name="onError">Told about a command whose handler failed.</param>
    public void Listen(Action<RemoteCommand> handler, Action<Exception>? onError = null)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_isListening)
        {
            throw new InvalidOperationException("The commands are taken already.");
        }

        _isListening = true;
        _ = AcceptAsync(handler, onError, _stopped.Token);
    }

    /// <summary>Hands a command to the running instance. False if there is none or it does not answer.</summary>
    public static async Task<bool> TrySendAsync(string socketPath, RemoteCommand command, TimeSpan? timeout = null)
    {
        using var limit = new CancellationTokenSource(timeout ?? DefaultTimeout);
        try
        {
            while (true)
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), limit.Token).ConfigureAwait(false);
                }
                catch (SocketException)
                {
                    // An instance that is just starting holds the lock before it has its socket.
                    await Task.Delay(RetryDelay, limit.Token).ConfigureAwait(false);
                    continue;
                }

                var line = Encoding.UTF8.GetBytes(RemoteCommands.Get(command).Name + "\n");
                await socket.SendAsync(line, limit.Token).ConfigureAwait(false);
                return await ReadLineAsync(socket, limit.Token).ConfigureAwait(false) == Accepted;
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ArgumentException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _stopped.Cancel();
        _listener.Dispose();

        // The socket goes first: once the lock is free, another instance may create its own at once. The lock
        // file stays, because deleting a locked file would let two instances each hold "the" lock.
        File.Delete(_socketPath);
        _lock.Dispose();
        _stopped.Dispose();
    }

    private async Task AcceptAsync(Action<RemoteCommand> handler, Action<Exception>? onError, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
                _ = ServeAsync(client, handler, onError, cancellationToken);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException exception)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                onError?.Invoke(exception);
                return;
            }
        }
    }

    private static async Task ServeAsync(Socket client, Action<RemoteCommand> handler, Action<Exception>? onError, CancellationToken stopped)
    {
        try
        {
            using (client)
            {
                // A client that says nothing is not allowed to stay.
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopped);
                limit.CancelAfter(DefaultTimeout);

                var isCommand = RemoteCommands.TryParse(await ReadLineAsync(client, limit.Token).ConfigureAwait(false), out var command);

                // Answered before the command runs: "quit" would otherwise take the answer with it.
                await client.SendAsync(Encoding.UTF8.GetBytes((isCommand ? Accepted : "unknown command") + "\n"), limit.Token).ConfigureAwait(false);
                if (!isCommand)
                {
                    return;
                }

                client.Shutdown(SocketShutdown.Both);
                handler(command);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The client went away.
        }
        catch (Exception exception)
        {
            onError?.Invoke(exception);
        }
    }

    private static async Task<string?> ReadLineAsync(Socket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaximumLineLength];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await socket.ReceiveAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            length += read;
            if (Array.IndexOf(buffer, (byte)'\n', 0, length) is var end and >= 0)
            {
                return Encoding.UTF8.GetString(buffer, 0, end);
            }
        }

        return null;
    }
}

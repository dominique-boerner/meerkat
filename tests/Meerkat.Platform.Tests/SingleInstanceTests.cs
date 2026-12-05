using System.Threading.Channels;
using Meerkat.Platform.Remote;

namespace Meerkat.Platform.Tests;

public sealed class SingleInstanceTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);

    // The path of a Unix socket is short by the rules of the system, so the folder is as well.
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mk-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Channel<RemoteCommand> _received = Channel.CreateUnbounded<RemoteCommand>();

    private string Socket => Path.Combine(_directory, "run", "meerkat.sock");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task ThereIsOnlyOneInstance_UntilItLeaves()
    {
        var first = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(first);
        Assert.Null(SingleInstance.TryAcquire(Socket));

        first.Dispose();
        first.Dispose();
        Assert.False(File.Exists(Socket));

        using var next = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(next);
        Assert.Null(await SingleInstance.TrySendAsync(Path.Combine(_directory, "nobody.sock"), RemoteCommand.Quit, Short));
    }

    [Fact]
    public async Task ASocketLeftBehindByACrash_IsReplaced()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Socket)!);
        File.WriteAllText(Socket, string.Empty);

        using var instance = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(instance);
        instance.Listen(Receive);

        Assert.NotNull(await SingleInstance.TrySendAsync(Socket, RemoteCommand.Search));
        Assert.Equal(RemoteCommand.Search, await Next());
    }

    [Fact]
    public void TheSocket_IsForTheUserAlone()
    {
        using var instance = SingleInstance.TryAcquire(Socket);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Socket));
    }

    [Fact]
    public async Task EveryCommand_Arrives()
    {
        using var instance = SingleInstance.TryAcquire(Socket)!;
        instance.Listen(Receive);

        foreach (var info in RemoteCommands.All)
        {
            Assert.Equal(string.Empty, await SingleInstance.TrySendAsync(Socket, info.Command));
            Assert.Equal(info.Command, await Next());
        }
    }

    [Fact]
    public async Task ACommand_IsDoneWhenItsSenderHearsBack_AndBringsItsAnswer()
    {
        using var instance = SingleInstance.TryAcquire(Socket)!;
        var done = false;
        instance.Listen(async command =>
        {
            await Task.Delay(100);
            done = true;
            return command == RemoteCommand.Status ? "panel: open\nvisible: yes\n" : null;
        });

        Assert.Equal("panel: open\nvisible: yes\n", await SingleInstance.TrySendAsync(Socket, RemoteCommand.Status));
        Assert.True(done);
    }

    [Fact]
    public async Task ALongAnswer_ArrivesWhole()
    {
        using var instance = SingleInstance.TryAcquire(Socket)!;
        var text = string.Concat(Enumerable.Range(0, 2000).Select(number => $"line {number}\n"));
        instance.Listen(_ => Task.FromResult<string?>(text));

        Assert.Equal(text, await SingleInstance.TrySendAsync(Socket, RemoteCommand.Status));
    }

    [Fact]
    public async Task ACommandSentWhileMeerkatStarts_WaitsForIt()
    {
        using var instance = SingleInstance.TryAcquire(Socket)!;
        var sent = SingleInstance.TrySendAsync(Socket, RemoteCommand.Search);

        instance.Listen(Receive);

        Assert.NotNull(await sent);
        Assert.Equal(RemoteCommand.Search, await Next());
    }

    [Fact]
    public async Task AnInstanceThatEndsOnACommand_StillCountsAsHavingTakenIt()
    {
        var instance = SingleInstance.TryAcquire(Socket)!;
        instance.Listen(_ =>
        {
            instance.Dispose();
            return Task.FromResult<string?>(null);
        });

        Assert.Equal(string.Empty, await SingleInstance.TrySendAsync(Socket, RemoteCommand.Quit));
    }

    [Fact]
    public async Task AHandlerThatFails_DoesNotStopTheNextCommand()
    {
        using var instance = SingleInstance.TryAcquire(Socket)!;
        var failures = Channel.CreateUnbounded<Exception>();
        instance.Listen(
            command => command == RemoteCommand.Search ? throw new InvalidOperationException("broken") : Receive(command),
            exception => failures.Writer.TryWrite(exception));

        await SingleInstance.TrySendAsync(Socket, RemoteCommand.Search);
        Assert.Equal("broken", (await failures.Reader.ReadAsync().AsTask().WaitAsync(Patience)).Message);
        await SingleInstance.TrySendAsync(Socket, RemoteCommand.Quit);
        Assert.Equal(RemoteCommand.Quit, await Next());
    }

    [Fact]
    public void Commands_AreKnownByWhatIsTyped()
    {
        Assert.True(RemoteCommands.TryParse("toggle", out var command));
        Assert.Equal(RemoteCommand.TogglePanel, command);
        Assert.False(RemoteCommands.TryParse("togle", out _));
        Assert.False(RemoteCommands.TryParse(null, out _));
        Assert.Equal(
            ["toggle", "search", "visibility", "capture-note", "capture-task", "status", "quit"],
            RemoteCommands.All.Select(info => info.Name));
        Assert.Contains("  status        Tell what Meerkat shows\n", RemoteCommands.Usage);
        Assert.Contains("  capture-note  Quick note\n", RemoteCommands.Usage);
    }

    private Task<string?> Receive(RemoteCommand command)
    {
        _received.Writer.TryWrite(command);
        return Task.FromResult<string?>(null);
    }

    private Task<RemoteCommand> Next() => _received.Reader.ReadAsync().AsTask().WaitAsync(Patience);
}

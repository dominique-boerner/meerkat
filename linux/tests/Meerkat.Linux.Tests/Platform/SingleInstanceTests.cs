using System.Threading.Channels;
using Meerkat.Platform.Remote;

namespace Meerkat.Linux.Tests.Platform;

public sealed class SingleInstanceTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly TemporaryDirectory _directory = new();
    private readonly Channel<RemoteCommand> _received = Channel.CreateUnbounded<RemoteCommand>();
    private readonly StringWriter _output = new();

    private string Socket => _directory.File("run/meerkat.sock");

    public void Dispose() => _directory.Dispose();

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
        Assert.False(await SingleInstance.TrySendAsync(_directory.File("nobody.sock"), RemoteCommand.Quit, TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public async Task ASocketLeftBehindByACrash_IsReplaced()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Socket)!);
        File.WriteAllText(Socket, string.Empty);

        using var instance = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(instance);
        instance.Listen(command => _received.Writer.TryWrite(command));

        Assert.True(await SingleInstance.TrySendAsync(Socket, RemoteCommand.Search));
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
        instance.Listen(command => _received.Writer.TryWrite(command));

        foreach (var info in RemoteCommands.All)
        {
            Assert.True(await SingleInstance.TrySendAsync(Socket, info.Command));
            Assert.Equal(info.Command, await Next());
        }
    }

    [Fact]
    public async Task ACommandSentWhileMeerkatStarts_WaitsForIt()
    {
        using var instance = SingleInstance.TryAcquire(Socket)!;
        var sent = SingleInstance.TrySendAsync(Socket, RemoteCommand.CaptureNote);

        instance.Listen(command => _received.Writer.TryWrite(command));

        Assert.True(await sent);
        Assert.Equal(RemoteCommand.CaptureNote, await Next());
    }

    [Fact]
    public async Task AHandlerThatFails_DoesNotStopTheNextCommand()
    {
        using var instance = SingleInstance.TryAcquire(Socket)!;
        var failures = Channel.CreateUnbounded<Exception>();
        instance.Listen(
            command =>
            {
                if (command == RemoteCommand.Search)
                {
                    throw new InvalidOperationException("broken");
                }

                _received.Writer.TryWrite(command);
            },
            exception => failures.Writer.TryWrite(exception));

        await SingleInstance.TrySendAsync(Socket, RemoteCommand.Search);
        Assert.Equal("broken", (await failures.Reader.ReadAsync().AsTask().WaitAsync(Patience)).Message);
        await SingleInstance.TrySendAsync(Socket, RemoteCommand.Quit);
        Assert.Equal(RemoteCommand.Quit, await Next());
    }

    [Fact]
    public async Task AStart_RunsOrPassesItsCommandOn()
    {
        var first = AppLaunch.Start(["toggle"], Socket, _output);
        using var instance = first.Instance;
        Assert.NotNull(instance);
        Assert.Equal(RemoteCommand.TogglePanel, first.Command);
        instance.Listen(command => _received.Writer.TryWrite(command));

        var second = await Task.Run(() => AppLaunch.Start(["capture-task"], Socket, _output));
        var third = AppLaunch.Start([], Socket, _output);

        Assert.Equal((null, 0), (second.Instance, second.ExitCode));
        Assert.Equal((null, 0), (third.Instance, third.ExitCode));
        Assert.Equal(RemoteCommand.CaptureTask, await Next());
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public void AStart_ThatOnlyAsksSomethingDoesNotRun()
    {
        Assert.Equal((null, 0), Decision("quit"));
        Assert.Equal((null, 0), Decision("--help"));
        Assert.Equal((null, 2), Decision("togle"));
        Assert.Contains("Meerkat is not running.", _output.ToString());
        Assert.Contains("Unknown command 'togle'.", _output.ToString());
        Assert.Contains("capture-note", _output.ToString());

        using var instance = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(instance);
    }

    private (SingleInstance? Instance, int ExitCode) Decision(string argument)
    {
        var decision = AppLaunch.Start([argument], Socket, _output);
        return (decision.Instance, decision.ExitCode);
    }

    private Task<RemoteCommand> Next() => _received.Reader.ReadAsync().AsTask().WaitAsync(Patience);
}

using System.Threading.Channels;
using Meerkat.Platform.Remote;

namespace Meerkat.Platform.Tests;

public sealed class AppLaunchTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mk-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Channel<RemoteCommand> _received = Channel.CreateUnbounded<RemoteCommand>();
    private readonly StringWriter _output = new();

    private string Socket => Path.Combine(_directory, "meerkat.sock");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task AStart_RunsOrPassesItsCommandOn()
    {
        var first = AppLaunch.Start(["toggle"], Socket, _output);
        using var instance = first.Instance;
        Assert.NotNull(instance);
        Assert.Equal(RemoteCommand.TogglePanel, first.Command);
        instance.Listen(command =>
        {
            _received.Writer.TryWrite(command);
            return Task.FromResult<string?>(null);
        });

        var second = await Task.Run(() => AppLaunch.Start(["search"], Socket, _output));
        var third = AppLaunch.Start([], Socket, _output);

        Assert.Equal((null, 0), (second.Instance, second.ExitCode));
        Assert.Equal((null, 0), (third.Instance, third.ExitCode));
        Assert.Equal(RemoteCommand.Search, await _received.Reader.ReadAsync().AsTask().WaitAsync(Patience));
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public async Task TheAnswerOfTheRunningMeerkat_IsPrinted()
    {
        using var instance = AppLaunch.Start([], Socket, _output).Instance!;
        instance.Listen(_ => Task.FromResult<string?>("panel: closed\n"));

        var asked = await Task.Run(() => AppLaunch.Start(["status"], Socket, _output));

        Assert.Equal((null, 0), (asked.Instance, asked.ExitCode));
        Assert.Equal("panel: closed\n", _output.ToString());
    }

    [Fact]
    public async Task AStart_IsNotLostToOneWhoOnlyLooksWhetherMeerkatRuns()
    {
        // One who asks whether Meerkat runs holds the lock of the place for the moment of its look. A
        // whole place stands in for it here, held for longer than any look.
        var looking = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(looking);

        // The place is given back by a thread of its own. A start waits a second for it at most, and
        // on a busy machine the thread pool, which the tests next to this one keep waiting, took
        // longer than that to come back from a delay.
        var givesBack = new Thread(() =>
        {
            Thread.Sleep(TimeSpan.FromMilliseconds(200));
            looking.Dispose();
        });
        givesBack.Start();
        var start = Task.Run(() => AppLaunch.Start([], Socket, _output));

        using var instance = (await start.WaitAsync(Patience)).Instance;
        Assert.NotNull(instance);
    }

    [Fact]
    public async Task AStart_GivesUpForAMeerkatThatHoldsItsPlaceButDoesNotAnswerYet()
    {
        // As a Meerkat that is still starting: it has its place and takes no commands yet.
        using var starting = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(starting);

        var second = await Task.Run(() => AppLaunch.Start([], Socket, _output)).WaitAsync(Patience);

        Assert.Equal((null, 0), (second.Instance, second.ExitCode));
    }

    [Fact]
    public void AStart_ThatOnlyAsksSomethingDoesNotRun()
    {
        Assert.Equal((null, 0), Decision("quit"));
        Assert.Equal((null, 1), Decision("status"));
        Assert.Equal((null, 0), Decision("--help"));
        Assert.Equal((null, 2), Decision("togle"));
        Assert.Contains("Meerkat is not running.", _output.ToString());
        Assert.Contains("Unknown command 'togle'.", _output.ToString());
        Assert.Contains("Usage: meerkat [command]", _output.ToString());

        // None of them kept the place.
        using var instance = SingleInstance.TryAcquire(Socket);
        Assert.NotNull(instance);
    }

    [Fact]
    public void OneWhoOnlyAsks_LooksAtThePlaceAndDoesNotTakeIt()
    {
        // To take the place is to build its socket anew, in place of what was at its path. That takes
        // long enough for a Meerkat that starts meanwhile to find its place held, and the check of the
        // start, which asks again and again, held it at each look of that Meerkat until it gave up.
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Socket, "left behind");

        Assert.Equal((null, 1), Decision("status"));
        Assert.Equal((null, 0), Decision("quit"));

        Assert.Equal("left behind", File.ReadAllText(Socket));
    }

    [Fact]
    public void OneWhoOnlyAsks_LeavesNothingBehindWhereNoMeerkatEverRan()
    {
        Assert.Equal((null, 1), Decision("status"));

        Assert.False(Directory.Exists(_directory));
    }

    private (SingleInstance? Instance, int ExitCode) Decision(string argument)
    {
        var decision = AppLaunch.Start([argument], Socket, _output);
        return (decision.Instance, decision.ExitCode);
    }
}

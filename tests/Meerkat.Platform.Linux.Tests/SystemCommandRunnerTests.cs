using System.ComponentModel;

namespace Meerkat.Platform.Linux.Tests;

/// <summary>Against the programs of a real Linux, so only there.</summary>
public sealed class SystemCommandRunnerTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(20);
    private readonly SystemCommandRunner _runner = new();

    [Fact]
    public void Input_ReachesTheProgramByteByByte()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // Neither a byte order mark nor a line break may be added to a secret.
        var result = _runner.Run("od", ["-An", "-tx1"], "ü", Generous);

        Assert.Equal("c3 bc", result.Output.Trim());
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public void OutputAndErrors_AreKeptApart()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var result = _runner.Run("sh", ["-c", "echo out; echo err >&2; exit 3"], input: null, Generous);

        Assert.Equal((3, "out\n", "err\n"), (result.ExitCode, result.Output, result.Error));
    }

    [Fact]
    public void AProgramThatHangs_IsEnded()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        Assert.Throws<TimeoutException>(() => _runner.Run("sleep", ["60"], input: null, TimeSpan.FromMilliseconds(200)));
    }

    [Fact]
    public void Programs_AreOnlyTakenFromTheFoldersOfThePath()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory.File("secret-tool"), string.Empty);

        Assert.Equal(directory.File("secret-tool"), SystemCommandRunner.Resolve("secret-tool", $"/nowhere:{directory.Path}"));

        // Neither the current folder nor entries relative to it count.
        Assert.Throws<Win32Exception>(() => SystemCommandRunner.Resolve("secret-tool", ".::relative:/nowhere"));
        Assert.Throws<Win32Exception>(() => SystemCommandRunner.Resolve("secret-tool", searchPath: null));
    }
}

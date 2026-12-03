using System.Globalization;
using Meerkat.Widgets.Server.Programs;

namespace Meerkat.Linux.Tests.Server;

public sealed class ProgramLauncherTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly string _home = Directory.CreateTempSubdirectory("meerkat-home-").FullName;
    private readonly string _logs = Directory.CreateTempSubdirectory("meerkat-logs-").FullName;

    public void Dispose()
    {
        Directory.Delete(_home, recursive: true);
        Directory.Delete(_logs, recursive: true);
    }

    [Fact]
    public async Task Arguments_ArriveAsTheyAre_AndTheExitCodeAndErrorsComeBack()
    {
        var exit = await Run("sh", "-c", "printf '%s\\n' \"$@\" >&2; echo quiet; exit 3", "sh", "a b", "$HOME; ls", "*", "~user", "~/x");

        Assert.Equal(3, exit.ExitCode);
        Assert.Equal($"a b\n$HOME; ls\n*\n~user\n{_home}/x", exit.ErrorTail);
        Assert.Empty(Directory.GetFiles(_logs));
    }

    [Fact]
    public async Task OnlyTheLastLinesOfTheErrorsAreKept_WithoutColors()
    {
        var exit = await Run("sh", "-c", "for i in 1 2 3 4 5 6 7 8; do printf '\\033[31mline %s\\033[0m\\n\\n' $i >&2; done");

        Assert.Equal(0, exit.ExitCode);
        Assert.Equal("line 4\nline 5\nline 6\nline 7\nline 8", exit.ErrorTail);
    }

    [Fact]
    public async Task ProgramOfTheUser_IsFoundWithoutItsFolderInThePath()
    {
        Script(".local/bin/helper", "echo \"helper in $PWD\" >&2");
        Script(".local/bin/tool", "echo \"$PATH\" >&2; helper");
        var launcher = new ProgramLauncher(_home, "/usr/bin:/bin", _logs);

        foreach (var program in new[] { "tool", "~/.local/bin/tool", ".local/bin/tool" })
        {
            var exit = await launcher.Start(program, []).WaitAsync(Timeout);

            Assert.Equal(0, exit.ExitCode);
            Assert.Equal($"{_home}/.local/bin:/usr/bin:/bin:/usr/local/bin:/snap/bin\nhelper in {_home}", exit.ErrorTail);
        }
    }

    [Fact]
    public async Task Program_HasASessionOfItsOwn_NoInput_AndTheUsualSignals()
    {
        var exit = await Run("sh", "-c", "read -r stat < /proc/$$/stat; set -- $stat; echo \"$1 $6\" >&2; readlink /proc/$$/fd/0 >&2; grep SigIgn /proc/$$/status >&2");

        var lines = exit.ErrorTail.Split('\n');
        var ids = lines[0].Split(' ');
        Assert.Equal(ids[0], ids[1]);
        Assert.Equal("/dev/null", lines[1]);

        // Bit 13 stands for SIGPIPE, which .NET ignores for itself.
        var ignored = long.Parse(lines[2].Split(':')[1].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        Assert.Equal(0, ignored & (1L << 12));
    }

    [Fact]
    public async Task ProgramEndedByASignal_Failed()
    {
        var exit = await Run("sh", "-c", "kill -TERM $$");

        Assert.Equal(143, exit.ExitCode);
    }

    [Fact]
    public async Task Start_DoesNotWaitForTheProgram_NorForWhatItLeavesRunning()
    {
        var launcher = new ProgramLauncher(_home, "/usr/bin:/bin", _logs);

        var task = launcher.Start("sh", ["-c", "sleep 1; sleep 30 & echo $! >&2"]);
        Assert.False(task.IsCompleted);
        var exit = await task.WaitAsync(Timeout);

        using var left = System.Diagnostics.Process.GetProcessById(int.Parse(exit.ErrorTail, CultureInfo.InvariantCulture));
        left.Kill();
    }

    [Theory]
    [InlineData("no-such-program-anywhere")]
    [InlineData("~/missing")]
    [InlineData("~/not-executable")]
    [InlineData("  ")]
    public void ProgramThatCannotBeStarted_SaysSoAtOnce(string program)
    {
        File.WriteAllText(Path.Combine(_home, "not-executable"), "#!/bin/sh\n");
        var launcher = new ProgramLauncher(_home, "/usr/bin:/bin", _logs);

        Assert.ThrowsAny<Exception>(() => { _ = launcher.Start(program, []); });
        Assert.Empty(Directory.GetFiles(_logs));
    }

    private Task<ProgramExit> Run(string program, params string[] arguments) =>
        new ProgramLauncher(_home, "/usr/bin:/bin", _logs).Start(program, arguments).WaitAsync(Timeout);

    private void Script(string path, string body)
    {
        var file = Path.Combine(_home, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"#!/bin/sh\n{body}\n");
        if (OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}

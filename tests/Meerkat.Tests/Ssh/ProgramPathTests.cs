using System.ComponentModel;
using System.Runtime.Versioning;
using Meerkat.Ssh;
using Meerkat.Widgets.Docker.Processes;

namespace Meerkat.Tests.Ssh;

/// <summary>
/// The current folder and the environment belong to the whole process, so nothing else runs beside the tests
/// that change them.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessWideCollection
{
    public const string Name = "Process wide";
}

/// <summary>Programs that are asked for by name come from the folders of PATH.</summary>
[Collection(ProcessWideCollection.Name)]
[UnsupportedOSPlatform("windows")]
public sealed class ProgramPathTests : IDisposable
{
    private const string Planted = "planted";

    private readonly TemporaryDirectory _folder = new();
    private readonly string _before = Directory.GetCurrentDirectory();

    public ProgramPathTests() => Directory.SetCurrentDirectory(_folder.Path);

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_before);
        _folder.Dispose();
    }

    [OnLinuxFact]
    public async Task AProgramInTheCurrentFolder_IsNotRunInPlaceOfTheOneInPath()
    {
        Plant("sh");

        var result = await new SystemProcessRunner().RunAsync("sh", ["-c", "echo real"], CancellationToken.None);

        Assert.Equal("real", result.StandardOutput.Trim());
    }

    [OnLinuxFact]
    public async Task AProgramThatIsOnlyInTheCurrentFolder_IsNotFound()
    {
        Plant("meerkat-test-program");
        var runner = new SystemProcessRunner();

        await Assert.ThrowsAsync<Win32Exception>(() => runner.RunAsync("meerkat-test-program", [], CancellationToken.None));
        await Assert.ThrowsAsync<Win32Exception>(async () =>
        {
            await foreach (var line in runner.StreamAsync("meerkat-test-program", [], CancellationToken.None))
            {
                Assert.Fail($"The program ran and said {line.Text}");
            }
        });
    }

    [OnLinuxFact]
    public async Task AnSshInTheCurrentFolder_IsNotRun()
    {
        Plant("ssh");
        var target = new SshTarget("host.invalid", User: null, Port: null, SshAuthentication.Agent, KeyFile: null);

        var result = await new OpenSshClient().RunAsync(target, "true", HostKeyPolicy.Strict, CancellationToken.None);

        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(Planted, result.Output);
    }

    [OnLinuxFact]
    public void AProgram_IsOnlyFoundAsAnExecutableFileInAFullFolderOfPath()
    {
        var plain = Directory.CreateDirectory(_folder.File("plain")).FullName;
        File.WriteAllText(Path.Combine(plain, "tool"), string.Empty);
        var folder = Directory.CreateDirectory(_folder.File("folder")).FullName;
        Directory.CreateDirectory(Path.Combine(folder, "tool"));
        var programs = Directory.CreateDirectory(_folder.File("programs")).FullName;
        Plant("programs/tool");
        Plant("tool");

        Assert.Equal(Path.Combine(programs, "tool"), ProgramPath.Find("tool", $".::programs:{plain}:{folder}:{programs}"));
        Assert.Throws<Win32Exception>(() => ProgramPath.Find("tool", ".::programs"));
        Assert.Throws<Win32Exception>(() => ProgramPath.Find("tool", searchPath: null));
    }

    [OnLinuxFact]
    public void ANameWithAFolder_StaysAsItIs() => Assert.Equal("/opt/tools/ssh", ProgramPath.Resolve("/opt/tools/ssh"));

    private void Plant(string name)
    {
        var file = _folder.File(name);
        File.WriteAllText(file, $"#!/bin/sh\necho {Planted}\n");
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}

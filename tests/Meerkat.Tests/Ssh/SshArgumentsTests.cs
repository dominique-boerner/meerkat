using Meerkat.Ssh;

namespace Meerkat.Tests.Ssh;

/// <summary>What ssh is told when it runs a command for Meerkat, which nobody watches.</summary>
public sealed class SshArgumentsTests
{
    private static readonly SshTarget Target = new("nas", User: null, Port: null, SshAuthentication.Agent, KeyFile: null);

    [Fact]
    public void ACommandThatStartsWithADash_IsNeverAnOptionOfSsh()
    {
        var arguments = OpenSshClient.BuildArguments(Target, HostKeyPolicy.Strict, "-oProxyCommand=calc.exe");

        // ssh goes on reading options after the host; after "--" it takes the host and what to run there, nothing else.
        Assert.Equal(["--", "nas", "-oProxyCommand=calc.exe"], arguments.TakeLast(3));
    }

    [Fact]
    public void ACommandOfMeerkat_ForwardsNeitherTheAgentNorPorts()
    {
        var command = OpenSshClient.BuildArguments(Target, HostKeyPolicy.Strict, "uptime");
        var terminal = OpenSshClient.BuildArguments(Target, HostKeyPolicy.Strict, command: null);

        // Whatever ~/.ssh/config forwards to this machine: a check that runs every few seconds hands nothing over.
        Assert.Contains("ForwardAgent=no", command);
        Assert.Contains("ForwardX11=no", command);
        Assert.Contains("ClearAllForwardings=yes", command);

        // A terminal is opened by the user, for whom their configuration is made.
        Assert.Equal(["nas"], terminal);
    }
}

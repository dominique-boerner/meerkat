using System.IO;
using System.Text;
using Meerkat.Ssh;

namespace Meerkat.Tests.Ssh;

/// <summary>The helper that hands the password to ssh answers the machine the password is for, and nobody else.</summary>
public sealed class PasswordPromptTests
{
    private static readonly SshTarget Target = new("build", "deploy", null, SshAuthentication.Password, null, "s3cret");

    private readonly List<(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment)> _calls = [];

    [Theory]
    [InlineData("deploy@build-01's password: ")]
    [InlineData("(deploy@build-01) Password: ")]
    public void ThePromptOfTheTarget_IsAnsweredWithThePassword(string prompt)
    {
        var output = new MemoryStream();

        var exitCode = OpenSshClient.AnswerPasswordPrompt([prompt], Helper("deploy@build-01"), output);

        Assert.Equal(0, exitCode);
        Assert.Equal("s3cret\n", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Theory]

    // A host on the way, as ProxyJump names one: its ssh inherits the helper, and it may well know the same user.
    [InlineData("deploy@jump's password: ")]
    [InlineData("(deploy@jump) Password: ")]
    [InlineData("root@build-01's password: ")]

    // A prompt that does not say whom it is from, as ssh before 8.5 shows the ones a host words itself.
    [InlineData("Password: ")]
    [InlineData("Enter passphrase for key '/home/jane/.ssh/id_ed25519': ")]
    [InlineData("The authenticity of host 'jump (10.0.0.1)' can't be established.\nAre you sure you want to continue connecting (yes/no/[fingerprint])? ")]
    [InlineData("")]
    public void AnyOtherPrompt_GetsNoAnswer_AndTheHelperEndsWithAnError(string prompt)
    {
        var output = new MemoryStream();

        var exitCode = OpenSshClient.AnswerPasswordPrompt([prompt], Helper("deploy@build-01"), output);

        Assert.Equal(1, exitCode);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void WithoutAPrompt_OrWithoutKnowingWhomThePasswordIsFor_NothingIsAnswered()
    {
        var output = new MemoryStream();

        Assert.Equal(1, OpenSshClient.AnswerPasswordPrompt([], Helper("deploy@build-01"), output));
        Assert.Equal(1, OpenSshClient.AnswerPasswordPrompt(["deploy@build-01's password: "], Helper(passwordFor: null), output));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void AStartThatIsNotOneOfTheHelper_IsLeftAlone()
    {
        var output = new MemoryStream();

        Assert.Null(OpenSshClient.AnswerPasswordPrompt(["--hidden"], _ => null, output));
        Assert.Equal(0, output.Length);
    }

    [Theory]

    // An alias of ~/.ssh/config: ssh names the host it stands for in its prompt, or the alias of its key.
    [InlineData("user deploy\nhostname 10.0.0.5\nport 22\n", "deploy@10.0.0.5")]
    [InlineData("user deploy\nhostname 10.0.0.5\nport 2222\nhostkeyalias my-box\n", "deploy@my-box")]
    public async Task ARunWithAPassword_TellsTheHelperWhosePromptToAnswer(string configuration, string passwordFor)
    {
        var client = Client(configuration);

        await client.RunAsync(Target, "uptime", HostKeyPolicy.Strict, CancellationToken.None);

        Assert.Equal(2, _calls.Count);
        Assert.Equal(["-G", "-l", "deploy", "build"], _calls[0].Arguments);
        Assert.Empty(_calls[0].Environment);
        Assert.Equal(passwordFor, _calls[1].Environment[OpenSshClient.PromptEnvironmentVariable]);
        Assert.Equal("s3cret", _calls[1].Environment[OpenSshClient.PasswordEnvironmentVariable]);
    }

    [Fact]
    public async Task WhereSshDoesNotSayWhatItWouldConnectTo_TheHelperIsToldNoName_AndAnswersNothing()
    {
        var client = Client(configuration: string.Empty);

        await client.RunAsync(Target, "uptime", HostKeyPolicy.Strict, CancellationToken.None);

        Assert.False(_calls[1].Environment.ContainsKey(OpenSshClient.PromptEnvironmentVariable));
    }

    [Fact]
    public async Task ARunWithAKey_AsksSshNothingFirst()
    {
        var client = Client("user deploy\nhostname 10.0.0.5\nport 22\n");

        await client.RunAsync(Target with { Authentication = SshAuthentication.Agent, Password = null }, "uptime", HostKeyPolicy.Strict, CancellationToken.None);

        Assert.DoesNotContain("-G", Assert.Single(_calls).Arguments);
    }

    private static Func<string, string?> Helper(string? passwordFor) => name => name switch
    {
        OpenSshClient.PasswordEnvironmentVariable => "s3cret",
        OpenSshClient.PromptEnvironmentVariable => passwordFor,
        _ => null,
    };

    private OpenSshClient Client(string configuration) => new("helper")
    {
        RunProgram = (_, arguments, environment, _) =>
        {
            _calls.Add((arguments, environment));
            return Task.FromResult(arguments.Contains("-G")
                ? new SshResult(configuration.Length > 0 ? 0 : 255, configuration, string.Empty, TimeSpan.Zero)
                : new SshResult(0, "ok", string.Empty, TimeSpan.Zero));
        },
    };
}

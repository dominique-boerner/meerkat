using System.IO;
using Meerkat.Ssh;

namespace Meerkat.Tests.Server;

/// <summary>A key seen for the first time is trusted only after the user confirmed its fingerprint.</summary>
public sealed class HostKeyConfirmationTests : IDisposable
{
    // "meerkat" in Base64 stands in for a key; its SHA-256 is what the fingerprint has to be.
    private const string Entry = "build-01 ssh-ed25519 bWVlcmthdA==";

    private static readonly SshTarget Target = new("build-01", "deploy", null, SshAuthentication.Password, null, "s3cret");

    private static readonly SshResult Unknown = new(255, string.Empty, "No ED25519 host key is known for build-01.\nHost key verification failed.", TimeSpan.Zero);

    private static readonly SshResult Success = new(0, "ok", string.Empty, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));
    private readonly List<(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment)> _calls = [];
    private readonly List<HostKeyOffer> _offers = [];

    private string KnownHosts => Path.Combine(_directory, ".ssh", "known_hosts");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task AKnownHost_IsReachedWithoutAQuestion()
    {
        var client = Client(trust: true, known: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(_offers);
        Assert.Contains("StrictHostKeyChecking=yes", Assert.Single(_calls).Arguments);
    }

    [Fact]
    public async Task AStrictCall_NeverAsks()
    {
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.Strict, CancellationToken.None);

        Assert.Equal(255, result.ExitCode);
        Assert.Empty(_offers);
        Assert.Single(_calls);
        Assert.False(File.Exists(KnownHosts));
    }

    [Fact]
    public async Task AConfirmedKey_IsTheOneThatIsStored()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(KnownHosts)!);
        File.WriteAllText(KnownHosts, "other ssh-ed25519 AAAA");
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        var offer = Assert.Single(_offers);
        Assert.Equal(["ssh-ed25519 SHA256:OQ8c8uEoqRfFsq88dVrKoC9I0eSDzipM+D5umO6RqyU"], offer.Fingerprints);
        Assert.Contains("build-01", offer.Question);
        Assert.Equal($"other ssh-ed25519 AAAA\n{Entry}\n", File.ReadAllText(KnownHosts));

        // Neither the attempt before the question nor the look at the key lets ssh accept it, and the
        // password is not handed over to look at a key.
        Assert.Equal(3, _calls.Count);
        Assert.Contains("StrictHostKeyChecking=yes", _calls[0].Arguments);
        Assert.Contains("PreferredAuthentications=none", _calls[1].Arguments);
        Assert.Empty(_calls[1].Environment);
        Assert.Contains("StrictHostKeyChecking=yes", _calls[2].Arguments);
    }

    [Fact]
    public async Task ARefusedKey_IsNotStored()
    {
        var client = Client(trust: false);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(SshFailureKind.HostKeyUnknown, SshFailure.Classify(result.Error).Kind);
        Assert.Single(_offers);
        Assert.False(File.Exists(KnownHosts));
        Assert.Equal(2, _calls.Count);
    }

    [Fact]
    public async Task WithNobodyToAsk_NothingIsAccepted()
    {
        var client = new OpenSshClient("helper") { KnownHostsPath = KnownHosts, RunProgram = Run(known: false) };

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(255, result.ExitCode);
        Assert.Single(_calls);
        Assert.False(File.Exists(KnownHosts));
    }

    [Fact]
    public void TheLookAtAKey_UsesAKnownHostsFileOfItsOwn()
    {
        var arguments = OpenSshClient.BuildKeyScanArguments(
            new SshTarget("nas", "pi", 2222, SshAuthentication.Agent, null),
            @"C:\Users\Jane Doe\Temp\key");

        Assert.Contains("UserKnownHostsFile=\"C:/Users/Jane Doe/Temp/key\"", arguments);
        Assert.Contains("GlobalKnownHostsFile=\"C:/Users/Jane Doe/Temp/key\"", arguments);
        Assert.Equal(["-p", "2222", "-l", "pi", "nas", "exit"], arguments.TakeLast(6));
    }

    private OpenSshClient Client(bool trust, bool known = false) => new("helper")
    {
        KnownHostsPath = KnownHosts,
        RunProgram = Run(known),
        ConfirmHostKey = (offer, _) =>
        {
            _offers.Add(offer);
            return Task.FromResult(trust);
        },
    };

    /// <summary>Behaves like ssh towards a host whose key is in known_hosts or is not.</summary>
    private Func<string, IReadOnlyList<string>, IReadOnlyDictionary<string, string>, CancellationToken, Task<SshResult>> Run(bool known) =>
        (_, arguments, environment, _) =>
        {
            _calls.Add((arguments, environment));
            const string option = "UserKnownHostsFile=";
            if (arguments.FirstOrDefault(argument => argument.StartsWith(option, StringComparison.Ordinal)) is { } file)
            {
                File.WriteAllText(file[option.Length..].Trim('"'), Entry + "\n");
                return Task.FromResult(new SshResult(255, string.Empty, "Permission denied.", TimeSpan.Zero));
            }

            var isKnown = known || (File.Exists(KnownHosts) && File.ReadAllText(KnownHosts).Contains(Entry));
            return Task.FromResult(isKnown ? Success : Unknown);
        };
}

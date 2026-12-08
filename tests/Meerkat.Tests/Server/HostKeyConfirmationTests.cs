using System.IO;
using System.Security.Cryptography;
using Meerkat.Ssh;

namespace Meerkat.Tests.Server;

/// <summary>A key seen for the first time is trusted only after the user confirmed its fingerprint.</summary>
public sealed class HostKeyConfirmationTests : IDisposable
{
    // "meerkat" in Base64 stands in for a key; its SHA-256 is what the fingerprint has to be.
    private const string Key = "bWVlcmthdA==";
    private const string Entry = $"build-01 ssh-ed25519 {Key}";

    private static readonly SshTarget Target = new("build-01", "deploy", null, SshAuthentication.Password, null, "s3cret");

    private static readonly SshResult Unknown = new(255, string.Empty, "No ED25519 host key is known for build-01.\nHost key verification failed.", TimeSpan.Zero);

    // The key the host had when it was trusted; "old" in Base64.
    private const string OldEntry = "build-01 ssh-ed25519 b2xk";

    private static readonly SshResult Changed = new(
        255,
        string.Empty,
        "@    WARNING: REMOTE HOST IDENTIFICATION HAS CHANGED!     @\nThe fingerprint for the ED25519 key sent by the remote host is\nSHA256:OQ8c8uEoqRfFsq88dVrKoC9I0eSDzipM+D5umO6RqyU.\nHost key verification failed.",
        TimeSpan.Zero);

    private static readonly SshResult Success = new(0, "ok", string.Empty, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));
    private readonly List<(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment)> _calls = [];
    private readonly List<HostKeyOffer> _offers = [];

    // The times ssh was asked what it would connect to, which are no connections.
    private readonly List<(IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment)> _lookups = [];

    // What ssh says it would connect to, and what it notes when it looks at the key.
    private string _configuration = "user deploy\nhostname build-01\nport 22\nhashknownhosts no\n";
    private string _noted = Entry + "\n";
    private string? _folderOfTheLook;
    private UnixFileMode _modeOfThatFolder;

    // What ssh-keygen was asked to take out of known_hosts, and whether it manages to.
    private readonly List<IReadOnlyList<string>> _removals = [];
    private bool _removalFails;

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
        // password is not handed over to look at a key, nor to ask ssh what it would connect to.
        Assert.Equal(3, _calls.Count);
        Assert.Contains("StrictHostKeyChecking=yes", _calls[0].Arguments);
        Assert.Contains("PreferredAuthentications=none", _calls[1].Arguments);
        Assert.Empty(_calls[1].Environment);
        Assert.Contains("StrictHostKeyChecking=yes", _calls[2].Arguments);
        Assert.All(_lookups, lookup => Assert.Empty(lookup.Environment));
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
    public async Task AKeyThatDiffersFromTheTrustedOne_IsNotOfferedWhereOnlyNewKeysAreAccepted()
    {
        Trusted(OldEntry);
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(SshFailureKind.HostKeyChanged, SshFailure.Classify(result.Error).Kind);
        Assert.Empty(_offers);
        Assert.Equal($"{OldEntry}\n", File.ReadAllText(KnownHosts));
    }

    [Fact]
    public async Task AKeyTheUserAskedToReplace_TakesThePlaceOfTheTrustedOneOnceTheyConfirmedIt()
    {
        Trusted("other ssh-ed25519 AAAA", OldEntry);
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.ReplaceChanged, CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        var offer = Assert.Single(_offers);
        Assert.True(offer.ReplacesTrustedKey);
        Assert.Equal("Changed host key", offer.Title);
        Assert.Contains("build-01 presents another key than the one in your known_hosts", offer.Question);
        Assert.Contains("ssh-ed25519 SHA256:OQ8c8uEoqRfFsq88dVrKoC9I0eSDzipM+D5umO6RqyU", offer.Question);
        Assert.Contains("instead of the one that was trusted", offer.Question);

        // The old key went in the step that added the new one, and no earlier.
        Assert.Equal(["-R", "build-01", "-f", KnownHosts], Assert.Single(_removals));
        Assert.Equal($"other ssh-ed25519 AAAA\n{Entry}\n", File.ReadAllText(KnownHosts));
    }

    [Fact]
    public async Task ARefusedReplacement_LeavesTheTrustedKeyWhereItIs()
    {
        Trusted(OldEntry);
        var client = Client(trust: false);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.ReplaceChanged, CancellationToken.None);

        Assert.Equal(SshFailureKind.HostKeyChanged, SshFailure.Classify(result.Error).Kind);
        Assert.Single(_offers);
        Assert.Empty(_removals);
        Assert.Equal($"{OldEntry}\n", File.ReadAllText(KnownHosts));
    }

    [Fact]
    public async Task WhereTheTrustedKeyCannotBeTakenOut_TheNewOneIsNotAddedEither()
    {
        Trusted(OldEntry);
        _removalFails = true;
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.ReplaceChanged, CancellationToken.None);

        Assert.Equal(SshFailureKind.HostKeyChanged, SshFailure.Classify(result.Error).Kind);
        Assert.Equal($"{OldEntry}\n", File.ReadAllText(KnownHosts));
    }

    [Fact]
    public async Task ToReplaceAKey_IsToAcceptANewOneAsWell()
    {
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.ReplaceChanged, CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        var offer = Assert.Single(_offers);
        Assert.False(offer.ReplacesTrustedKey);
        Assert.Equal("Unknown host key", offer.Title);
        Assert.Contains("is not in your known_hosts yet", offer.Question);
        Assert.Empty(_removals);
        Assert.Equal($"{Entry}\n", File.ReadAllText(KnownHosts));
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
    public async Task TheLookAtAKey_KeepsItsFileInAFolderOnlyTheUserCanWriteTo()
    {
        var client = Client(trust: true);

        await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        // The temporary folder itself is shared by all users of a Linux computer.
        Assert.NotNull(_folderOfTheLook);
        Assert.NotEqual(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), _folderOfTheLook);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, _modeOfThatFolder);
        }

        Assert.False(Directory.Exists(_folderOfTheLook));
    }

    [Theory]
    [InlineData("* ssh-rsa b3RoZXI=")]
    [InlineData("other ssh-ed25519 b3RoZXI=")]
    [InlineData("build-01,other ssh-ed25519 b3RoZXI=")]
    [InlineData("@cert-authority build-01 ssh-ed25519 b3RoZXI=")]
    [InlineData("build-01 ssh-ed25519 not-a-key")]
    public async Task ALookThatHoldsALineForAnythingButTheHost_IsRefusedAsAWhole(string line)
    {
        _noted = $"{Entry}\n{line}\n";
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(SshFailureKind.HostKeyUnknown, SshFailure.Classify(result.Error).Kind);
        Assert.Empty(_offers);
        Assert.False(File.Exists(KnownHosts));
    }

    [Theory]
    [InlineData("hostname 10.0.0.5\nport 22\n", "10.0.0.5")]
    [InlineData("hostname 10.0.0.5\nport 2222\n", "[10.0.0.5]:2222")]
    [InlineData("hostname 10.0.0.5\nport 2222\nhostkeyalias build\n", "build")]
    public async Task AKey_IsFiledUnderTheNameSshLooksItUpBy(string configuration, string name)
    {
        // An alias of ~/.ssh/config stands for another host name, maybe on a port of its own.
        _configuration = configuration;
        _noted = $"{name} ssh-ed25519 {Key} noted by somebody\n";
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal($"{name} ssh-ed25519 {Key}\n", File.ReadAllText(KnownHosts));
    }

    [Fact]
    public async Task ALookThatNamesTheHostOtherwiseThanSshDoes_IsRefused()
    {
        _configuration = "hostname 10.0.0.5\nport 22\n";
        var client = Client(trust: true);

        await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Empty(_offers);
        Assert.False(File.Exists(KnownHosts));
    }

    [Fact]
    public async Task WhereSshHashesTheNamesOfHosts_TheKeyIsFiledUnderAHashedNameAsWell()
    {
        _configuration = "hostname build-01\nport 22\nhashknownhosts yes\n";
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        var fields = File.ReadAllText(KnownHosts).TrimEnd('\n').Split(' ');
        Assert.Equal(["ssh-ed25519", Key], fields[1..]);

        // "|1|salt|hash", the hash being the one of the name with that salt.
        var name = fields[0].Split('|');
        Assert.Equal([string.Empty, "1"], name[..2]);
        Assert.Equal(Convert.ToBase64String(HMACSHA1.HashData(Convert.FromBase64String(name[2]), "build-01"u8)), name[3]);
    }

    [Fact]
    public async Task WhereSshDoesNotSayWhatItWouldConnectTo_NoKeyIsOffered()
    {
        // An ssh from before 2015 does not know the question.
        _configuration = string.Empty;
        var client = Client(trust: true);

        var result = await client.RunAsync(Target, "uptime", HostKeyPolicy.AcceptNew, CancellationToken.None);

        Assert.Equal(255, result.ExitCode);
        Assert.Empty(_offers);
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

        // One line under the plain name of the host, whatever ~/.ssh/config says, so that it can be compared.
        Assert.Contains("HashKnownHosts=no", arguments);
        Assert.Contains("CheckHostIP=no", arguments);
    }

    [Fact]
    public void WhatSshWouldConnectTo_IsAskedForThePortAndTheUserOfTheTarget()
    {
        var arguments = OpenSshClient.BuildLookupArguments(new SshTarget("nas", "pi", 2222, SshAuthentication.Agent, null));

        Assert.Equal(["-G", "-p", "2222", "-l", "pi", "nas"], arguments);
    }

    private void Trusted(params string[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(KnownHosts)!);
        File.WriteAllText(KnownHosts, string.Concat(entries.Select(entry => entry + "\n")));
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

    /// <summary>
    /// Behaves like ssh towards a host whose key is in known_hosts, is not, or is another one there, and
    /// like ssh-keygen when it takes a host out of that file.
    /// </summary>
    private Func<string, IReadOnlyList<string>, IReadOnlyDictionary<string, string>, CancellationToken, Task<SshResult>> Run(bool known) =>
        (program, arguments, environment, _) =>
        {
            if (program.StartsWith("ssh-keygen", StringComparison.Ordinal))
            {
                _removals.Add(arguments);
                if (_removalFails)
                {
                    return Task.FromResult(new SshResult(255, string.Empty, "known_hosts: Permission denied", TimeSpan.Zero));
                }

                var kept = File.ReadAllLines(arguments[3]).Where(line => !line.StartsWith(arguments[1] + " ", StringComparison.Ordinal));
                File.WriteAllText(arguments[3], string.Concat(kept.Select(line => line + "\n")));
                return Task.FromResult(Success);
            }

            if (arguments.Contains("-G"))
            {
                _lookups.Add((arguments, environment));
                return Task.FromResult(new SshResult(_configuration.Length > 0 ? 0 : 255, _configuration, string.Empty, TimeSpan.Zero));
            }

            _calls.Add((arguments, environment));
            const string option = "UserKnownHostsFile=";
            if (arguments.FirstOrDefault(argument => argument.StartsWith(option, StringComparison.Ordinal)) is { } file)
            {
                var path = file[option.Length..].Trim('"');
                _folderOfTheLook = Path.GetDirectoryName(path)!;
                if (!OperatingSystem.IsWindows())
                {
                    _modeOfThatFolder = File.GetUnixFileMode(_folderOfTheLook);
                }

                File.WriteAllText(path, _noted);
                return Task.FromResult(new SshResult(255, string.Empty, "Permission denied.", TimeSpan.Zero));
            }

            var trusted = File.Exists(KnownHosts) ? File.ReadAllText(KnownHosts) : string.Empty;
            if (known || trusted.Contains(Key))
            {
                return Task.FromResult(Success);
            }

            return Task.FromResult(trusted.Contains("build-01 ") ? Changed : Unknown);
        };
}

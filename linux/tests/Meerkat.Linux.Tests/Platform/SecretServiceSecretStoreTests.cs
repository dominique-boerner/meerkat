using System.ComponentModel;
using Meerkat.Platform.Processes;
using Meerkat.Platform.Secrets;

namespace Meerkat.Linux.Tests.Platform;

public sealed class SecretServiceSecretStoreTests
{
    private const string Secret = "tökén-123 $(x) \"quoted\"";

    private readonly FakeKeyring _keyring = new();
    private readonly List<string> _log = [];

    private SecretServiceSecretStore Store => new("Meerkat.Tests:", _keyring, _log.Add);

    [Fact]
    public void ASecret_IsKeptReplacedAndDeleted()
    {
        Assert.Null(Store.Read("git/1"));

        Store.Write("git/1", Secret);
        Assert.Equal(Secret, Store.Read("git/1"));
        Store.Write("git/1", "replaced");
        Assert.Equal("replaced", Store.Read("git/1"));

        Store.Delete("git/1");
        Store.Delete("git/1");
        Assert.Null(Store.Read("git/1"));

        // Nothing stored is not worth a word in the log.
        Assert.Empty(_log);
    }

    [Fact]
    public void ASecret_TravelsThroughStandardInputAndNeverAsAnArgument()
    {
        Store.Write("machine/7", Secret);

        var (arguments, input) = Assert.Single(_keyring.Calls);
        Assert.Equal(Secret, input);
        Assert.Equal(["store", "--label=Meerkat.Tests:machine/7", "application", "meerkat", "key", "Meerkat.Tests:machine/7"], arguments);
        Assert.DoesNotContain(arguments, argument => argument.Contains("123", StringComparison.Ordinal));
    }

    [Fact]
    public void AKeyringThatCannotBeAsked_ReadsAsEmptyAndRefusesToStore()
    {
        _keyring.Error = "secret-tool: Cannot create an item in a locked collection";

        Assert.Null(Store.Read("git/1"));
        var failure = Assert.Throws<SecretStoreException>(() => Store.Write("git/1", Secret));

        Assert.Contains("locked collection", failure.Message);
        Assert.DoesNotContain("123", failure.Message);
        Assert.DoesNotContain("123", Assert.Single(_log));
    }

    [Fact]
    public void WithoutSecretTool_SavingSaysWhatToInstall_AndDeletingDoesNoHarm()
    {
        _keyring.IsMissing = true;

        Assert.Null(Store.Read("git/1"));
        Assert.Contains("libsecret-tools", Assert.Throws<SecretStoreException>(() => Store.Write("git/1", Secret)).Message);

        // A machine that signs in with a key deletes its password when it is saved; that must work all the same.
        Store.Delete("machine/7");
    }

    [Fact]
    public void ASecretThatStaysAfterDeleting_IsAFailure()
    {
        Store.Write("git/1", Secret);
        _keyring.RefusesToClear = true;

        Assert.Throws<SecretStoreException>(() => Store.Delete("git/1"));
    }

    /// <summary>Answers like "secret-tool" does.</summary>
    private sealed class FakeKeyring : ICommandRunner
    {
        private readonly Dictionary<string, string> _secrets = [];

        public List<(IReadOnlyList<string> Arguments, string? Input)> Calls { get; } = [];

        public bool IsMissing { get; set; }

        public bool RefusesToClear { get; set; }

        public string? Error { get; set; }

        public CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? input, TimeSpan timeout)
        {
            Assert.Equal("secret-tool", fileName);
            Calls.Add((arguments, input));
            if (IsMissing)
            {
                throw new Win32Exception(2);
            }

            if (Error is not null)
            {
                return new CommandResult(1, string.Empty, Error);
            }

            var key = arguments[^1];
            switch (arguments[0])
            {
                case "store":
                    _secrets[key] = input!;
                    return new CommandResult(0, string.Empty, string.Empty);
                case "lookup":
                    return _secrets.TryGetValue(key, out var secret)
                        ? new CommandResult(0, secret, string.Empty)
                        : new CommandResult(1, string.Empty, string.Empty);
                default:
                    return !RefusesToClear && _secrets.Remove(key)
                        ? new CommandResult(0, string.Empty, string.Empty)
                        : new CommandResult(1, string.Empty, string.Empty);
            }
        }
    }
}

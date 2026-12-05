using System.ComponentModel;
using Meerkat.Abstractions;
using Meerkat.Platform.Processes;

namespace Meerkat.Platform.Secrets;

/// <summary>The keyring of the user could not be used. The message never holds a secret.</summary>
public sealed class SecretStoreException(string message) : Exception(message);

/// <summary>
/// Keeps secrets in the user's keyring through the Secret Service, which KWallet and GNOME Keyring provide.
/// It is reached with "secret-tool" of libsecret; a secret only ever travels through its standard input and
/// output, never as an argument, which every process of the computer could read.
/// </summary>
/// <param name="keyPrefix">Keeps the entries of Meerkat apart from those of its tests.</param>
/// <param name="log">Told why a secret could not be read, which the contract has no other way to say.</param>
public sealed class SecretServiceSecretStore(
    string keyPrefix = "Meerkat:",
    ICommandRunner? runner = null,
    Action<string>? log = null) : IWidgetSecretStore
{
    private const string Tool = "secret-tool";
    private const string MissingTool = "secret-tool was not found. Install it, on Ubuntu with the package libsecret-tools.";

    // Generous, because a locked wallet asks the user for its password first.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly ICommandRunner _runner = runner ?? new SystemCommandRunner();

    /// <summary>
    /// Returns null if there is none, and also if the keyring cannot be asked, as the store of Windows does:
    /// the widgets then say that nothing is stored, and the reason goes to the log.
    /// </summary>
    public string? Read(string key)
    {
        try
        {
            var result = Run(["lookup", .. Attributes(key)], input: null);
            if (result.ExitCode == 0)
            {
                // Taken as it is: secret-tool adds no line break when it writes into a pipe.
                return result.Output;
            }

            // Nothing found is told by the exit code alone; an actual problem comes with a message.
            if (result.Error.Trim() is { Length: > 0 } error)
            {
                log?.Invoke($"Reading the secret '{key}' failed: {error}");
            }
        }
        catch (SecretStoreException exception)
        {
            log?.Invoke($"Reading the secret '{key}' failed: {exception.Message}");
        }

        return null;
    }

    public void Write(string key, string secret)
    {
        var result = Run(["store", $"--label={keyPrefix}{key}", .. Attributes(key)], secret);
        if (result.ExitCode != 0)
        {
            throw Failure("The secret could not be stored", result);
        }
    }

    public void Delete(string key)
    {
        CommandResult result;
        try
        {
            result = Run(["clear", .. Attributes(key)], input: null);
        }
        catch (SecretStoreException exception)
        {
            // Machines without a password delete theirs when they are saved. That must also work where there
            // is no keyring, and so nothing that could be left behind.
            log?.Invoke($"Deleting the secret '{key}' failed: {exception.Message}");
            return;
        }

        // "Nothing to delete" and "could not delete" end alike; only a secret that is still there is a failure.
        if (result.ExitCode != 0 && Read(key) is not null)
        {
            throw Failure("The secret could not be deleted", result);
        }
    }

    private string[] Attributes(string key) => ["application", "meerkat", "key", keyPrefix + key];

    private CommandResult Run(IReadOnlyList<string> arguments, string? input)
    {
        try
        {
            return _runner.Run(Tool, arguments, input, Timeout);
        }
        catch (Win32Exception)
        {
            throw new SecretStoreException(MissingTool);
        }
        catch (TimeoutException)
        {
            throw new SecretStoreException("The keyring did not answer. Is it waiting to be unlocked?");
        }
    }

    private static SecretStoreException Failure(string what, CommandResult result) =>
        new($"{what}: {(result.Error.Trim() is { Length: > 0 } error ? error : $"exit code {result.ExitCode}")}");
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Meerkat.Ssh;

/// <summary>
/// What ssh makes of a target once ~/.ssh/config is applied. The address the user entered does not say where
/// a key belongs: an alias is filed in known_hosts under the host name it stands for.
/// </summary>
/// <param name="KnownHostsName">The name ssh looks a key of this host up by.</param>
/// <param name="HashesNames">Whether ssh keeps names in known_hosts hashed, as HashKnownHosts asks for.</param>
/// <param name="SignInName">"user@host" as ssh words it when it asks for the password of this host.</param>
internal sealed record SshDestination(string KnownHostsName, bool HashesNames, string SignInName)
{
    private const int DefaultPort = 22;
    private const int SaltBytes = 20;

    /// <summary>Reads what "ssh -G" printed, one option per line; null if that does not say which host is meant.</summary>
    public static SshDestination? Read(string configuration)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in configuration.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = line.IndexOf(' ', StringComparison.Ordinal);
            if (separator > 0)
            {
                options.TryAdd(line[..separator], line[(separator + 1)..].Trim());
            }
        }

        if (!options.TryGetValue("hostname", out var host)
            || host.Length == 0
            || !int.TryParse(options.GetValueOrDefault("port"), NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        {
            return null;
        }

        // As ssh itself names a host: a HostKeyAlias stands for everything, and only a port other than the
        // usual one is part of the name. A prompt never names the port.
        var alias = options.GetValueOrDefault("hostkeyalias") is { Length: > 0 } configured ? configured : null;
        return new SshDestination(
            alias ?? (port == DefaultPort ? host : $"[{host}]:{port}"),
            options.GetValueOrDefault("hashknownhosts") == "yes",
            $"{options.GetValueOrDefault("user")}@{alias ?? host}");
    }

    /// <summary>The first field of a line of known_hosts for this host, hashed anew each time where names are hashed.</summary>
    public string ToKnownHostsField()
    {
        if (!HashesNames)
        {
            return KnownHostsName;
        }

        // "|1|salt|hash" is the format of known_hosts, which leaves no choice of the hash.
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = HMACSHA1.HashData(salt, Encoding.UTF8.GetBytes(KnownHostsName));
        return $"|1|{Convert.ToBase64String(salt)}|{Convert.ToBase64String(hash)}";
    }
}

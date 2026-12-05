using System.Security.Cryptography;

namespace Meerkat.Ssh;

/// <summary>The key of a host that is not in known_hosts yet, for the user to compare before it is trusted.</summary>
/// <param name="Host">The host as the user entered it.</param>
/// <param name="Fingerprints">One line per key, such as "ssh-ed25519 SHA256:…", as ssh itself writes fingerprints.</param>
/// <param name="Entries">The lines that go into known_hosts, as ssh wrote them for this connection.</param>
internal sealed record HostKeyOffer(string Host, IReadOnlyList<string> Fingerprints, IReadOnlyList<string> Entries)
{
    public string Question =>
        $"{Host} is not in your known_hosts yet. It presents:\n\n{string.Join('\n', Fingerprints)}\n\n"
        + "Compare the fingerprint with the one the machine itself reports. Trust this key and connect?";

    /// <summary>Reads the entries of a known_hosts file; null if it holds no key.</summary>
    public static HostKeyOffer? Read(string host, IEnumerable<string> lines)
    {
        var fingerprints = new List<string>();
        var entries = new List<string>();
        foreach (var line in lines.Select(line => line.Trim()))
        {
            // "host key-type base64"; lines that start with a marker or a hash sign are no keys of this host.
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || line.StartsWith('#') || line.StartsWith('@'))
            {
                continue;
            }

            try
            {
                var hash = SHA256.HashData(Convert.FromBase64String(parts[2]));
                fingerprints.Add($"{parts[1]} SHA256:{Convert.ToBase64String(hash).TrimEnd('=')}");
                entries.Add(line);
            }
            catch (FormatException)
            {
                // A key that cannot be shown cannot be confirmed either.
            }
        }

        return entries.Count == 0 ? null : new HostKeyOffer(host, fingerprints, entries);
    }
}

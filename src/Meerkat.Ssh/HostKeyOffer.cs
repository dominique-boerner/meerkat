using System.Security.Cryptography;

namespace Meerkat.Ssh;

/// <summary>The key a host presents and known_hosts does not have, for the user to compare before it is trusted.</summary>
/// <param name="Host">The host as the user entered it.</param>
/// <param name="Fingerprints">One line per key, such as "ssh-ed25519 SHA256:…", as ssh itself writes fingerprints.</param>
/// <param name="Entries">The lines that go into known_hosts.</param>
internal sealed record HostKeyOffer(string Host, IReadOnlyList<string> Fingerprints, IReadOnlyList<string> Entries)
{
    /// <summary>
    /// known_hosts has another key for this host, which the offered one is to take the place of. That is what
    /// an attack looks like as well, so the question has to say it.
    /// </summary>
    public bool ReplacesTrustedKey { get; init; }

    public string Title => ReplacesTrustedKey ? "Changed host key" : "Unknown host key";

    public string Question => ReplacesTrustedKey
        ? $"{Host} presents another key than the one in your known_hosts:\n\n{string.Join('\n', Fingerprints)}\n\n"
            + "After reinstalling the machine this is normal; otherwise somebody else may be answering in its place. "
            + "Compare the fingerprint with the one the machine itself reports. "
            + "Trust this key instead of the one that was trusted, and connect?"
        : $"{Host} is not in your known_hosts yet. It presents:\n\n{string.Join('\n', Fingerprints)}\n\n"
            + "Compare the fingerprint with the one the machine itself reports. Trust this key and connect?";

    /// <summary>
    /// Reads the keys ssh noted for a host; null if there is none, or if a line is for anything but that
    /// host. What goes into known_hosts is written anew for the host, so that nothing a line brought along
    /// gets there.
    /// </summary>
    /// <param name="host">The host as the user entered it.</param>
    /// <param name="destination">What ssh makes of that host.</param>
    public static HostKeyOffer? Read(string host, SshDestination destination, IEnumerable<string> lines)
    {
        var fingerprints = new List<string>();
        var entries = new List<string>();
        foreach (var line in lines.Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')))
        {
            // "host key-type base64". ssh notes the one host it was sent to: a line for another host, for
            // several, or with a marker in front was put there by somebody else, and then none of it counts.
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || parts[0] != destination.KnownHostsName)
            {
                return null;
            }

            try
            {
                var hash = SHA256.HashData(Convert.FromBase64String(parts[2]));
                fingerprints.Add($"{parts[1]} SHA256:{Convert.ToBase64String(hash).TrimEnd('=')}");
                entries.Add($"{destination.ToKnownHostsField()} {parts[1]} {parts[2]}");
            }
            catch (FormatException)
            {
                // A key that cannot be shown cannot be confirmed either.
                return null;
            }
        }

        return entries.Count == 0 ? null : new HostKeyOffer(host, fingerprints, entries);
    }
}

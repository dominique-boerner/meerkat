using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Meerkat.App.Updates;

/// <summary>
/// The detached signature of the checksum file of a release: ECDSA with SHA-256, DER encoded, as
/// "openssl dgst -sha256 -sign" writes it. The checksum file names every download with its version,
/// so one signature covers all of them.
/// </summary>
public static partial class UpdateSignature
{
    private const string BuiltInKeysResource = "update-signing-keys.pem";

    /// <summary>The public keys built into this version; empty while updates are not signed.</summary>
    public static IReadOnlyList<string> ReadBuiltInKeys()
    {
        using var stream = typeof(UpdateSignature).Assembly.GetManifestResourceStream(BuiltInKeysResource)
            ?? throw new InvalidOperationException($"{BuiltInKeysResource} is missing from the build.");
        using var reader = new StreamReader(stream);
        return ReadKeys(reader.ReadToEnd());
    }

    /// <summary>The public keys in a PEM text. Whatever surrounds them is a comment.</summary>
    public static IReadOnlyList<string> ReadKeys(string text) => [.. PublicKeyBlock().Matches(text).Select(match => match.Value)];

    /// <summary>Whether one of the keys signed exactly these bytes. More than one allows for a change of keys.</summary>
    public static bool IsValid(IReadOnlyList<string> publicKeys, byte[] content, byte[] signature) =>
        publicKeys.Any(publicKey =>
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKey);
            return key.VerifyData(content, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        });

    [GeneratedRegex(@"-----BEGIN PUBLIC KEY-----[A-Za-z0-9+/=\s]+-----END PUBLIC KEY-----")]
    private static partial Regex PublicKeyBlock();
}

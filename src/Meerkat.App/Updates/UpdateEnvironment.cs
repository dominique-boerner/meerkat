using System.Reflection;
using Meerkat.Platform;

namespace Meerkat.App.Updates;

/// <param name="SigningKeys">Public keys a release has to be signed with; null or empty accepts unsigned ones.</param>
public sealed record UpdateEnvironment(
    SemanticVersion InstalledVersion,
    bool IsSelfContained,
    string StagingDirectory,
    IReadOnlyList<string>? SigningKeys = null)
{
    private const string SelfContainedMetadataKey = "SelfContained";

    /// <param name="stagingDirectory">Where a downloaded version waits until it is installed.</param>
    public static UpdateEnvironment ForCurrentProcess(string stagingDirectory)
    {
        var assembly = typeof(UpdateEnvironment).Assembly;
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        SemanticVersion.TryParse(informationalVersion, out var installedVersion);

        // Written at build time, because the two download flavors cannot be told apart reliably at run time.
        var isSelfContained = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Any(attribute => attribute.Key == SelfContainedMetadataKey
                              && string.Equals(attribute.Value, bool.TrueString, StringComparison.OrdinalIgnoreCase));

        return new UpdateEnvironment(installedVersion, isSelfContained, stagingDirectory, UpdateSignature.ReadBuiltInKeys());
    }
}

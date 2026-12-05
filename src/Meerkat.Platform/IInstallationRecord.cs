namespace Meerkat.Platform;

/// <summary>
/// What the operating system lists as the installed version of Meerkat. Whoever installed Meerkat wrote
/// it, so after Meerkat replaced itself it would still name the version that was installed first.
/// </summary>
public interface IInstallationRecord
{
    /// <summary>Makes the record name the version that is running. Does nothing where there is no record of this copy.</summary>
    /// <returns>True if the record was changed.</returns>
    bool Refresh(SemanticVersion runningVersion);
}

namespace Meerkat.Platform;

/// <summary>Puts a downloaded version in place of the running one. How that is done depends on the system.</summary>
public interface IUpdateInstaller
{
    /// <summary>False for builds that cannot replace themselves, such as multi-file development builds.</summary>
    bool IsSupported { get; }

    /// <summary>
    /// True where the folder of the program may only be written to by an administrator, as under
    /// "Program Files". Installing then makes the system ask for administrator rights.
    /// </summary>
    bool NeedsAdministrator => false;

    /// <summary>
    /// True where <see cref="Install"/> takes the file of a release as it was downloaded, such as the
    /// disk image for macOS, which <see cref="IUpdateHandOver.AssetName"/> names. False where it takes
    /// the executable that was unpacked from the archive for Windows.
    /// </summary>
    bool InstallsRelease => false;

    /// <summary>
    /// Puts the new version in place of the installed one.
    /// </summary>
    /// <param name="stagedPath">The new executable, or the file of the release where <see cref="InstallsRelease"/> is true.</param>
    void Install(string stagedPath);

    /// <summary>Removes what a previous installation left behind.</summary>
    void RemoveLeftovers();
}

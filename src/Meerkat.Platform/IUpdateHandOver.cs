namespace Meerkat.Platform;

/// <summary>
/// Takes a new version that Meerkat downloaded where it does not put it in place itself: it says which
/// file of a release fits this copy, where it goes, and brings the user to it. Looking for a new version
/// and installing it are two things; a system that cannot do the second can still do the first.
/// </summary>
public interface IUpdateHandOver
{
    /// <summary>False where this copy is not what a release offers, such as a build from the source.</summary>
    bool IsSupported { get; }

    /// <summary>What to do with the file, in a sentence for the user.</summary>
    string Instruction { get; }

    /// <summary>The folder for downloads of the user, which is where the file is put.</summary>
    string DownloadsDirectory { get; }

    /// <summary>The name of the file of a release that this copy is replaced with.</summary>
    /// <param name="selfContained">True where the running copy brings its runtime.</param>
    string AssetName(SemanticVersion version, bool selfContained);

    /// <summary>Brings the user to the file: opens it, or shows it where the files are looked at.</summary>
    void Show(string path);
}

/// <summary>For a system where Meerkat replaces itself, or where nothing is known to hand a download to.</summary>
public sealed class NoUpdateHandOver : IUpdateHandOver
{
    public bool IsSupported => false;

    public string Instruction => string.Empty;

    public string DownloadsDirectory => throw new NotSupportedException("A new version is not handed over on this system.");

    public string AssetName(SemanticVersion version, bool selfContained) =>
        throw new NotSupportedException("A new version is not handed over on this system.");

    public void Show(string path) => throw new NotSupportedException("A new version is not handed over on this system.");
}

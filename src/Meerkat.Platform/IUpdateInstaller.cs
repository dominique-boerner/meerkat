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

    /// <summary>Puts the staged executable in place of the installed one.</summary>
    void Install(string stagedExecutablePath);

    /// <summary>Removes what a previous installation left behind.</summary>
    void RemoveLeftovers();
}

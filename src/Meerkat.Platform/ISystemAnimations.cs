namespace Meerkat.Platform;

/// <summary>
/// Whether the user wants windows to move. Desktops have a setting for people whom animations disturb or
/// make unwell, and Meerkat is to keep to it like the windows of the system do.
/// </summary>
public interface ISystemAnimations
{
    /// <summary>
    /// False once the user turned animations off. It is asked for each time something is about to move,
    /// so that a change of the setting takes effect without a restart. True where the system has no such
    /// setting or does not tell.
    /// </summary>
    bool AreEnabled { get; }
}

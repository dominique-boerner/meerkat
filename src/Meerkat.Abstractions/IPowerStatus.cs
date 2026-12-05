namespace Meerkat.Abstractions;

/// <summary>
/// What the computer runs on, for a widget that holds back costly work while there is only the
/// battery. The shell offers it as a service; a widget asks for it in its constructor.
/// </summary>
public interface IPowerStatus
{
    /// <summary>False as well when the computer has no battery or does not tell.</summary>
    bool IsOnBattery { get; }
}

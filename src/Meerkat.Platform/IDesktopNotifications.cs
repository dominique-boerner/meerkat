namespace Meerkat.Platform;

/// <summary>
/// Messages the system shows on its own, outside of any window of Meerkat: for what the user should hear of
/// while nothing of Meerkat is in view.
/// </summary>
public interface IDesktopNotifications
{
    /// <summary>False where Meerkat cannot have the system show a message.</summary>
    bool IsSupported { get; }

    /// <summary>
    /// Hands the message to the system, which decides how and for how long it is shown, if at all. Both texts
    /// are plain text, and a system may cut what is long. To be called on the thread of the user interface.
    /// Fails where the system cannot take it, so the caller decides what is lost then.
    /// </summary>
    /// <exception cref="NotSupportedException">Where <see cref="IsSupported"/> is false.</exception>
    Task ShowAsync(string title, string message, CancellationToken cancellationToken = default);
}

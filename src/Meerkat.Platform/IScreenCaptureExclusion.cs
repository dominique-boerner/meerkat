namespace Meerkat.Platform;

/// <summary>
/// Keeps the windows of Meerkat out of what others see of the screen: a shared screen, a recording, a
/// screenshot. The user goes on seeing them.
/// </summary>
public interface IScreenCaptureExclusion
{
    /// <summary>False where the system cannot leave a window out of what is captured.</summary>
    bool IsSupported { get; }

    /// <summary>Must be called on the UI thread. Does nothing where it is not supported.</summary>
    void SetEnabled(bool enabled);
}

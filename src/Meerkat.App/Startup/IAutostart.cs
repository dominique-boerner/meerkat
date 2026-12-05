namespace Meerkat.App.Startup;

/// <summary>Whether Meerkat starts on its own when the user signs in.</summary>
public interface IAutostart
{
    bool IsEnabled { get; }

    void SetEnabled(bool isEnabled);
}

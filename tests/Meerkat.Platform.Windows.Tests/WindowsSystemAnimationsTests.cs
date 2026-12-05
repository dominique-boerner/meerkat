namespace Meerkat.Platform.Windows.Tests;

public sealed class WindowsSystemAnimationsTests
{
    // What the user of this computer chose is not for a test to know or to change; that Windows answers is.
    [Fact]
    public void Windows_TellsWhetherAnimationsAreOn()
    {
        var animations = new WindowsSystemAnimations();

        _ = animations.AreEnabled;
    }
}

namespace Meerkat.Platform.Windows.Tests;

public sealed class WindowsPowerStatusTests
{
    // Whether this computer runs on its battery is not for a test to know; that Windows answers is.
    [Fact]
    public void Windows_TellsWhatTheComputerRunsOn()
    {
        var status = new WindowsPowerStatus();

        _ = status.IsOnBattery;
    }
}

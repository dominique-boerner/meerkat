namespace Meerkat.Platform.MacOS.Tests;

public sealed class MacApplicationTests
{
    // Where the test runs on Windows, a path of macOS is read with the separators of Windows.
    [OnMacOSFact]
    public void AProgramInsideAnApp_BelongsToThatApp()
    {
        Assert.Equal("/Applications/Meerkat.app", MacApplication.FindBundle("/Applications/Meerkat.app/Contents/MacOS/Meerkat"));
    }

    [Theory]
    [InlineData("/Users/ada/meerkat/bin/Debug/net10.0/Meerkat")]
    [InlineData("/Applications/Meerkat/Contents/MacOS/Meerkat")]
    [InlineData("/Meerkat")]
    public void AProgramElsewhere_BelongsToNoApp(string executable)
    {
        Assert.Null(MacApplication.FindBundle(executable));
    }
}

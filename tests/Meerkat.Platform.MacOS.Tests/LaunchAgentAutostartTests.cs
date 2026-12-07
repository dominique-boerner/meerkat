using System.Xml.Linq;

namespace Meerkat.Platform.MacOS.Tests;

public sealed class LaunchAgentAutostartTests
{
    [Fact]
    public void AnApp_IsOpenedAsAnAppAtSignIn()
    {
        var plist = XDocument.Parse(LaunchAgentAutostart.Describe("/Applications/Meerkat.app/Contents/MacOS/Meerkat", "/Applications/Meerkat.app"));

        Assert.Equal(["/usr/bin/open", "-a", "/Applications/Meerkat.app"], Arguments(plist));
        Assert.Contains(plist.Descendants("key"), key => key.Value == "RunAtLoad" && (key.NextNode as XElement)?.Name == "true");
        Assert.Contains(plist.Descendants("string"), value => value.Value == MacApplication.Id);
    }

    [Fact]
    public void AProgramOutsideAnApp_IsStartedItself()
    {
        var plist = XDocument.Parse(LaunchAgentAutostart.Describe("/Users/ada/Meerkat & Co/Meerkat", bundlePath: null));

        Assert.Equal(["/Users/ada/Meerkat & Co/Meerkat"], Arguments(plist));
    }

    [Fact]
    public void SwitchingOnAndOff_WritesAndRemovesTheAgent()
    {
        using var directory = new TemporaryDirectory();
        var autostart = new LaunchAgentAutostart("/Applications/Meerkat.app/Contents/MacOS/Meerkat", "/Applications/Meerkat.app", directory.Path);

        autostart.SetEnabled(true);
        Assert.True(autostart.IsEnabled);
        Assert.True(File.Exists(Path.Combine(directory.Path, MacApplication.Id + ".plist")));

        autostart.SetEnabled(false);
        Assert.False(autostart.IsEnabled);
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory.Path));
    }

    private static string[] Arguments(XDocument plist) =>
        [.. plist.Descendants("key").Single(key => key.Value == "ProgramArguments").ElementsAfterSelf("array").Single().Elements("string").Select(value => value.Value)];
}

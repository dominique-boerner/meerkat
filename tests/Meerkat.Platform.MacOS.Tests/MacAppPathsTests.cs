using System.Text;

namespace Meerkat.Platform.MacOS.Tests;

public sealed class MacAppPathsTests
{
    private static readonly string Library = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "Users", "ada", "Library");
    private static readonly string Program = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "Applications", "Meerkat.app", "Contents", "MacOS");

    private readonly MacAppPaths _paths = new(Library, Program);

    [Fact]
    public void TheSettings_AreInTheApplicationSupportOfTheUser()
    {
        Assert.Equal(Path.Combine(Library, "Application Support", "Meerkat", "settings.json"), _paths.SettingsFile);
    }

    [Fact]
    public void TheErrorLog_IsWhereTheAppConsoleLooks()
    {
        Assert.Equal(Path.Combine(Library, "Logs", "Meerkat", "error.log"), _paths.ErrorLogFile);
    }

    [Fact]
    public void Plugins_AreLookedForWithTheUserAndInsideTheApp()
    {
        Assert.Equal(Path.Combine(Library, "Application Support", "Meerkat", "plugins"), _paths.UserPluginDirectory);
        Assert.Equal(
            [Path.Combine(Library, "Application Support", "Meerkat", "plugins"), Path.Combine(Program, "plugins")],
            _paths.PluginDirectories);
    }

    [Fact]
    public void TheSocket_FitsTheLimitOfMacOS_ForAUsualName()
    {
        var paths = new MacAppPaths("/Users/somebody.with.a.long.name/Library", Program);

        // sockaddr_un of macOS holds 104 bytes, the terminating zero included.
        Assert.True(Encoding.UTF8.GetByteCount(paths.ControlSocket) < 104, paths.ControlSocket);
    }
}

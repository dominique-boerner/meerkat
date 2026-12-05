namespace Meerkat.Platform.Windows.Tests;

public sealed class WindowsAppPathsTests
{
    private readonly WindowsAppPaths _paths = new(
        @"C:\Users\ada\AppData\Roaming",
        @"C:\Users\ada\AppData\Local",
        @"C:\Program Files\Meerkat");

    // Where versions before found their files; a path that moves would lose the settings of everybody.
    [Fact]
    public void SettingsAndTheErrorLog_AreInTheRoamingProfile()
    {
        Assert.Equal(@"C:\Users\ada\AppData\Roaming\Meerkat\settings.json", _paths.SettingsFile);
        Assert.Equal(@"C:\Users\ada\AppData\Roaming\Meerkat\error.log", _paths.ErrorLogFile);
    }

    [Fact]
    public void Plugins_AreLookedForInTheLocalProfileAndNextToTheProgram()
    {
        Assert.Equal(@"C:\Users\ada\AppData\Local\Meerkat\plugins", _paths.UserPluginDirectory);
        Assert.Equal(
            [@"C:\Users\ada\AppData\Local\Meerkat\plugins", @"C:\Program Files\Meerkat\plugins"],
            _paths.PluginDirectories);
    }

    [Fact]
    public void ADownloadedVersion_WaitsInTheLocalProfile()
    {
        Assert.Equal(@"C:\Users\ada\AppData\Local\Meerkat\updates", _paths.UpdateStagingDirectory);
    }

    [Fact]
    public void TheSocketForCommands_IsInTheLocalProfile()
    {
        Assert.Equal(@"C:\Users\ada\AppData\Local\Meerkat\meerkat.sock", _paths.ControlSocket);
    }

    // The longest name Windows allows a user is twenty characters.
    [Fact]
    public void TheSocketForCommands_HasAPathAsShortAsASocketNeeds()
    {
        var paths = new WindowsAppPaths(@"C:\Users\abcdefghijklmnopqrst\AppData\Roaming", @"C:\Users\abcdefghijklmnopqrst\AppData\Local", @"C:\Program Files\Meerkat");

        Assert.InRange(paths.ControlSocket.Length, 1, 100);
    }

    [Fact]
    public void WithoutFolders_ThoseOfTheCurrentUserAreUsed()
    {
        var paths = new WindowsAppPaths();

        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), paths.SettingsFile);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), paths.UserPluginDirectory);
    }
}

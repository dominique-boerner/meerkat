namespace Meerkat.Platform.Linux.Tests;

public sealed class LinuxAppPathsTests
{
    private static readonly string Home = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "home", "ada");
    private static readonly string Config = Path.Combine(Home, ".config");
    private static readonly string Data = Path.Combine(Home, ".local", "share");
    private static readonly string Runtime = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "run", "user", "1000");
    private static readonly string Program = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "opt", "meerkat");

    private readonly LinuxAppPaths _paths = new(Config, Data, Runtime, Program);

    [Fact]
    public void SettingsAndTheErrorLog_AreWithTheConfigurationOfTheUser()
    {
        Assert.Equal(Path.Combine(Config, "Meerkat", "settings.json"), _paths.SettingsFile);
        Assert.Equal(Path.Combine(Config, "Meerkat", "error.log"), _paths.ErrorLogFile);
    }

    [Fact]
    public void Plugins_AreLookedForWithTheDataOfTheUserAndNextToTheProgram()
    {
        Assert.Equal(Path.Combine(Data, "Meerkat", "plugins"), _paths.UserPluginDirectory);
        Assert.Equal(
            [Path.Combine(Data, "Meerkat", "plugins"), Path.Combine(Program, "plugins")],
            _paths.PluginDirectories);
    }

    [Fact]
    public void ADownloadedVersion_WaitsWithTheDataOfTheUser()
    {
        Assert.Equal(Path.Combine(Data, "Meerkat", "updates"), _paths.UpdateStagingDirectory);
    }

    [Fact]
    public void TheSocketForCommands_IsInTheRuntimeDirectory()
    {
        Assert.Equal(Path.Combine(Runtime, "meerkat.sock"), _paths.ControlSocket);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative")]
    public void TheSocketForCommands_IsWithTheSettings_WhereTheSessionHasNoRuntimeDirectory(string? runtimeDirectory)
    {
        var paths = new LinuxAppPaths(Config, Data, runtimeDirectory, Program);

        Assert.Equal(Path.Combine(Config, "Meerkat", "meerkat.sock"), paths.ControlSocket);
    }

    // On a new account the folders do not exist yet; the paths must be there all the same.
    [Fact]
    public void WithoutFolders_ThoseOfTheCurrentUserAreUsed()
    {
        var paths = new LinuxAppPaths();

        Assert.True(Path.IsPathRooted(paths.SettingsFile));
        Assert.True(Path.IsPathRooted(paths.UserPluginDirectory));
        Assert.EndsWith(Path.Combine("Meerkat", "settings.json"), paths.SettingsFile);
    }

    [Fact]
    public void OnLinux_ThePathsFollowTheBaseDirectoriesOfXdg()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set ? set : Path.Combine(home, ".config");

        Assert.Equal(Path.Combine(config, "Meerkat", "settings.json"), new LinuxAppPaths().SettingsFile);
    }
}

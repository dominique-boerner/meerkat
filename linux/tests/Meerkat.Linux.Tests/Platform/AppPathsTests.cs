using Meerkat.Platform;

namespace Meerkat.Linux.Tests.Platform;

public sealed class AppPathsTests
{
    [Fact]
    public void Files_LiveWhereXdgPutsThem()
    {
        var configuration = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);

        Assert.Equal(Path.Combine(configuration, "Meerkat", "settings.json"), AppPaths.SettingsFile);
        Assert.Equal(Path.Combine(configuration, "Meerkat", "error.log"), AppPaths.ErrorLogFile);
        Assert.EndsWith("/Meerkat/plugins", AppPaths.PluginDirectories[0]);
    }

    [Fact]
    public void TheControlSocket_IsInTheRuntimeDirectoryWhereThereIsOne()
    {
        Assert.Equal("/run/user/1000/meerkat.sock", AppPaths.GetControlSocket("/run/user/1000", "/home/a/.config/Meerkat"));
        Assert.Equal("/home/a/.config/Meerkat/meerkat.sock", AppPaths.GetControlSocket(null, "/home/a/.config/Meerkat"));
        Assert.Equal("/home/a/.config/Meerkat/meerkat.sock", AppPaths.GetControlSocket("relative", "/home/a/.config/Meerkat"));
    }

    [Theory]
    [InlineData("/tmp/.mount_x/usr/bin/Meerkat", "/home/a/Meerkat.AppImage", "/tmp/.mount_x", "/home/a/Meerkat.AppImage")]
    [InlineData("/opt/meerkat/Meerkat", "/home/a/Editor.AppImage", "/tmp/.mount_y", "/opt/meerkat/Meerkat")]
    [InlineData("/opt/meerkat/Meerkat", null, null, "/opt/meerkat/Meerkat")]
    public void AnAppImage_IsStartedByItsImage_AndOnlyByItsOwn(string process, string? image, string? directory, string expected) =>
        Assert.Equal(expected, LinuxApplication.Resolve(process, image, directory));

    [Theory]
    [InlineData("/home/a/.config/Meerkat/settings.json", "~/.config/Meerkat/settings.json")]
    [InlineData("/home/ab/settings.json", "/home/ab/settings.json")]
    public void Paths_AreShownWithoutTheNameOfTheHomeFolder(string path, string shown) =>
        Assert.Equal(shown, AppPaths.Shorten(path, "/home/a"));
}

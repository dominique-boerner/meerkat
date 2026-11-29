using Meerkat.App.Updates;
using Microsoft.Win32;

namespace Meerkat.Tests.App;

public sealed class SetupRegistrationTests : IDisposable
{
    private const string ExecutablePath = @"C:\Users\someone\AppData\Local\Programs\Meerkat\Meerkat.exe";

    // A key of its own, so that removing it does not take the keys of other tests along.
    private readonly string _keyPath = $@"Software\Meerkat.Tests.Setup\{Guid.NewGuid():N}";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);

    [Fact]
    public void Refresh_NamesTheRunningVersionAfterMeerkatReplacedItself()
    {
        // What the setup of 1.2.0 wrote, with the trailing backslash it puts after the folder.
        WriteEntry(@"C:\Users\someone\AppData\Local\Programs\Meerkat\", "1.2.0", major: 1, minor: 2);
        var registration = new SetupRegistration(ExecutablePath, FakeReleaseFeed.Parse("2.3.1"), _keyPath);

        Assert.True(registration.Refresh());

        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        Assert.Equal("2.3.1", key?.GetValue("DisplayVersion"));
        Assert.Equal(2, key?.GetValue("MajorVersion"));
        Assert.Equal(3, key?.GetValue("MinorVersion"));
        Assert.Null(key?.GetValue("VersionMajor"));

        Assert.False(registration.Refresh());
    }

    [Fact]
    public void Refresh_LeavesTheEntryOfAnotherCopyAlone()
    {
        WriteEntry(@"D:\Tools\Meerkat\", "1.2.0", major: 1, minor: 2);

        Assert.False(new SetupRegistration(ExecutablePath, FakeReleaseFeed.Parse("2.3.1"), _keyPath).Refresh());

        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        Assert.Equal("1.2.0", key?.GetValue("DisplayVersion"));
    }

    [Fact]
    public void Refresh_DoesNothingForACopyThatWasNotInstalled()
    {
        Assert.False(new SetupRegistration(ExecutablePath, FakeReleaseFeed.Parse("2.3.1"), _keyPath).Refresh());
        Assert.False(new SetupRegistration(null, FakeReleaseFeed.Parse("2.3.1"), _keyPath).Refresh());

        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        Assert.Null(key);
    }

    private void WriteEntry(string location, string version, int major, int minor)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_keyPath);
        key.SetValue("InstallLocation", location);
        key.SetValue("DisplayVersion", version);
        key.SetValue("MajorVersion", major, RegistryValueKind.DWord);
        key.SetValue("MinorVersion", minor, RegistryValueKind.DWord);
    }
}

using System.Runtime.InteropServices;
using Meerkat.App.Plugins;

namespace Meerkat.Views.Tests;

/// <summary>Where Meerkat looks for a native library a plugin brings along.</summary>
public sealed class PluginNativeLibrariesTests
{
    private static readonly string Plugin = Path.Combine("plugins", "Sample");

    [Fact]
    public void OnWindows_ALibraryIsADll_BesideThePluginOrWithTheLibrariesOfWindows()
    {
        string[] expected =
        [
            Path.Combine(Plugin, "sqlite3.dll"),
            Path.Combine(Plugin, "runtimes", "win-x64", "native", "sqlite3.dll"),
        ];

        Assert.Equal(expected, PluginLoadContext.NativeCandidates(Plugin, "sqlite3", isWindows: true, Architecture.X64));
        Assert.Equal(expected, PluginLoadContext.NativeCandidates(Plugin, "sqlite3.dll", isWindows: true, Architecture.X64));
    }

    [Fact]
    public void OnLinux_ALibraryIsAskedForByItsFullNameOrWithoutLibAndSo()
    {
        var native = Path.Combine(Plugin, "runtimes", "linux-x64", "native");

        Assert.Equal(
            [
                Path.Combine(Plugin, "sqlite3"),
                Path.Combine(native, "sqlite3"),
                Path.Combine(Plugin, "sqlite3.so"),
                Path.Combine(native, "sqlite3.so"),
                Path.Combine(Plugin, "libsqlite3.so"),
                Path.Combine(native, "libsqlite3.so"),
            ],
            PluginLoadContext.NativeCandidates(Plugin, "sqlite3", isWindows: false, Architecture.X64));
    }

    [Fact]
    public void OnMacOS_ALibraryIsADylib_BesideThePluginOrWithTheLibrariesOfMacOS()
    {
        var native = Path.Combine(Plugin, "runtimes", "osx-arm64", "native");

        Assert.Equal(
            [
                Path.Combine(Plugin, "sqlite3"),
                Path.Combine(native, "sqlite3"),
                Path.Combine(Plugin, "sqlite3.dylib"),
                Path.Combine(native, "sqlite3.dylib"),
                Path.Combine(Plugin, "libsqlite3.dylib"),
                Path.Combine(native, "libsqlite3.dylib"),
            ],
            PluginLoadContext.NativeCandidates(Plugin, "sqlite3", isWindows: false, Architecture.Arm64, isMacOS: true));
    }

    [Theory]
    [InlineData(true, Architecture.Arm64, "win-arm64")]
    [InlineData(false, Architecture.Arm64, "linux-arm64")]
    public void TheLibrariesOfOneSystem_AreThoseOfTheProcessorMeerkatRunsOn(bool isWindows, Architecture architecture, string folder)
    {
        Assert.Contains(
            PluginLoadContext.NativeCandidates(Plugin, "sqlite3", isWindows, architecture),
            candidate => candidate.Contains(Path.Combine("runtimes", folder, "native"), StringComparison.Ordinal));
    }
}

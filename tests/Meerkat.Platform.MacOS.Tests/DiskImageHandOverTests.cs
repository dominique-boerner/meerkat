using System.Runtime.InteropServices;

namespace Meerkat.Platform.MacOS.Tests;

public sealed class DiskImageHandOverTests
{
    private const string Home = "/Users/kim";
    private const string Bundle = "/Applications/Meerkat.app";

    [Theory]
    [InlineData(Architecture.Arm64, "Meerkat-2.11.0-osx-arm64.dmg")]
    [InlineData(Architecture.X64, "Meerkat-2.11.0-osx-x64.dmg")]
    public void TheDiskImage_IsTheOneForTheProcessor_WhicheverFlavourIsAskedFor(Architecture architecture, string expected)
    {
        var handOver = new DiskImageHandOver(Bundle, Home, architecture);

        Assert.Equal(expected, handOver.AssetName(new SemanticVersion(2, 11, 0), selfContained: true));
        Assert.Equal(expected, handOver.AssetName(new SemanticVersion(2, 11, 0), selfContained: false));
    }

    [Fact]
    public void OnlyACopyThatRunsFromAnApp_IsHandedADiskImage()
    {
        Assert.True(new DiskImageHandOver(Bundle, Home, Architecture.Arm64).IsSupported);
        Assert.False(new DiskImageHandOver(bundlePath: null, Home, Architecture.Arm64).IsSupported);
    }

    [Fact]
    public void TheDiskImage_GoesToDownloads_AndIsOpenedToBeShown()
    {
        var opened = new List<string>();
        var handOver = new DiskImageHandOver(Bundle, Home, Architecture.Arm64, opened.Add);
        var image = Path.Combine(handOver.DownloadsDirectory, "Meerkat-2.11.0-osx-arm64.dmg");

        handOver.Show(image);

        Assert.Equal(Path.Combine(Home, "Downloads"), handOver.DownloadsDirectory);
        Assert.Equal([image], opened);
    }
}

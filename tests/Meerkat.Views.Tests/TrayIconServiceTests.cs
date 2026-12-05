using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Meerkat.App.Overlay;
using Meerkat.App.Tray;
using Meerkat.Tests.App;
using SkiaSharp;

namespace Meerkat.Views.Tests;

public sealed class TrayIconServiceTests : IDisposable
{
    private readonly UpdateTestContext _updates = new();

    public void Dispose() => _updates.Dispose();

    [Fact]
    public Task Menu_HasNoEntryForAnUpdate_WhileNoneWaits() => Headless.Run(() =>
    {
        using var tray = new TrayIconService(new OverlayState(), _updates.ViewModel);

        Assert.DoesNotContain(Shown(tray), header => header.Contains("update", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, Separators(tray));
        Assert.False(tray.ShowsBadge);
    });

    [Fact]
    public Task Menu_OffersToInstallAnUpdate_OnceItIsDownloaded() => Headless.Run(async () =>
    {
        using var tray = new TrayIconService(new OverlayState(), _updates.ViewModel);
        _updates.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");

        await _updates.Service.CheckAsync(userInitiated: false);

        // Right below the heading, set apart from what is always there.
        Assert.Equal("Install update 1.1.0", Shown(tray)[1]);
        Assert.Equal(3, Separators(tray));
        Assert.True(tray.Menu.Items.OfType<NativeMenuItem>().Single(item => item.Header == "Install update 1.1.0").IsEnabled);
        Assert.True(tray.ShowsBadge);
    });

    [Theory]
    [InlineData("meerkat-tray-light.ico")]
    [InlineData("meerkat-tray-dark.ico")]
    public Task Badge_IsADotInTheTopRightCornerOfTheIcon(string fileName) => Headless.Run(() =>
    {
        using var file = AssetLoader.Open(new Uri($"avares://Meerkat/Assets/{fileName}"));
        using var icon = TrayIconService.AddBadge(file);
        using var png = new MemoryStream();
        icon.Save(png, new PngBitmapEncoderOptions());
        png.Position = 0;
        using var pixels = SKBitmap.Decode(png);

        var dot = pixels.GetPixel(pixels.Width - (pixels.Width / 5), pixels.Height / 5);
        Assert.Equal((0x5B, 0xB6, 0xFF, 0xFF), (dot.Red, dot.Green, dot.Blue, dot.Alpha));

        // The corner opposite is as the icon has it: empty.
        Assert.Equal(0, pixels.GetPixel(0, pixels.Height - 1).Alpha);
    });

    private static List<string> Shown(TrayIconService tray) =>
        [.. tray.Menu.Items.OfType<NativeMenuItem>()
            .Where(item => item is not NativeMenuItemSeparator && item.IsVisible)
            .Select(item => item.Header ?? string.Empty)];

    private static int Separators(TrayIconService tray) =>
        tray.Menu.Items.OfType<NativeMenuItemSeparator>().Count(separator => separator.IsVisible);
}

using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Meerkat.App.Overlay;
using Meerkat.App.Tray;
using Meerkat.Platform;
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

    [Fact]
    public Task MenuBarIcon_TakesThePlaceOfTheTrayIcon_WithTheMenuOfAMac() => Headless.Run(() =>
    {
        var state = new OverlayState();
        state.SetVisible(true);
        state.SetHotkeyTexts("⌃⌥M", "Ctrl+Alt+H");
        using var icon = new FakeMenuBarIcon();
        using var tray = new TrayIconService(state, _updates.ViewModel, icon);
        var toggles = 0;
        var exits = 0;
        tray.TogglePanelRequested += (_, _) => toggles++;
        tray.ExitRequested += (_, _) => exits++;

        // In the words of a Mac, and without the keys in the text: the menu names them beside the entry,
        // in whichever way they were written.
        Assert.True(icon.IsShown);
        Assert.Equal(
            ["Open Panel", "Pause Meerkat", "", "Settings…", "", "Quit Meerkat"],
            icon.Entries.Select(entry => entry.Title));
        Assert.Equal("Ctrl+Alt+M", icon.Entries[0].Shortcut?.ToString());
        Assert.Equal("Ctrl+Alt+H", icon.Entries[1].Shortcut?.ToString());

        // A click on the icon is the panel; the entry of the menu does the same.
        icon.Click();
        icon.Entries[0].Run!();
        Assert.Equal(2, toggles);
        icon.Entries[^1].Run!();
        Assert.Equal(1, exits);

        // The menu follows the state, as that of the tray icon does.
        state.SetPanelOpen(true);
        Assert.Equal("Close Panel", icon.Entries[0].Title);
        state.SetVisible(false);
        Assert.Equal("Resume Meerkat", icon.Entries[1].Title);
        Assert.False(icon.Entries[0].IsEnabled);
    });

    [Fact]
    public Task MenuBarIcon_OffersAnUpdateFirst_OnceItIsDownloaded() => Headless.Run(async () =>
    {
        using var icon = new FakeMenuBarIcon();
        using var tray = new TrayIconService(new OverlayState(), _updates.ViewModel, icon);
        _updates.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");

        await _updates.Service.CheckAsync(userInitiated: false);

        Assert.Equal("Install update 1.1.0", icon.Entries[0].Title);
        Assert.True(icon.Entries[1].IsSeparator);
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

    private sealed class FakeMenuBarIcon : IMenuBarIcon
    {
        public event EventHandler? Clicked;

        public bool IsShown { get; private set; }

        public IReadOnlyList<MenuBarEntry> Entries { get; private set; } = [];

        public PixelRectangle? Bounds => IsShown ? new PixelRectangle(1500, 0, 24, 24) : null;

        public void Click() => Clicked?.Invoke(this, EventArgs.Empty);

        public void Show() => IsShown = true;

        public void SetState(MenuBarIconState state, string toolTip)
        {
        }

        public void SetMenu(IReadOnlyList<MenuBarEntry> entries) => Entries = entries;

        public void Dispose() => IsShown = false;
    }
}

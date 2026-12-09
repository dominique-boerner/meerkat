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
    public Task MenuBarIcon_TakesThePlaceOfTheTrayIcon_WithTheSameMenu() => Headless.Run(() =>
    {
        var state = new OverlayState();
        using var icon = new FakeMenuBarIcon();
        using var tray = new TrayIconService(state, _updates.ViewModel, icon);
        var belowIcon = 0;
        var toggles = 0;
        tray.PanelRequestedFromIcon += (_, _) => belowIcon++;
        tray.TogglePanelRequested += (_, _) => toggles++;

        Assert.True(icon.IsShown);
        Assert.Equal(Shown(tray), icon.Entries.Where(entry => !entry.IsSeparator).Select(entry => entry.Title));
        Assert.Equal(Separators(tray), icon.Entries.Count(entry => entry.IsSeparator));

        // A click on the icon opens the panel below it; the entry of the menu does what it does elsewhere.
        icon.Click();
        icon.Entries.Single(entry => entry.Title.StartsWith("Open panel", StringComparison.Ordinal)).Run!();
        Assert.Equal((1, 1), (belowIcon, toggles));

        // The menu follows the state, as that of the tray icon does.
        state.SetPanelOpen(true);
        Assert.Contains(icon.Entries, entry => entry.Title.StartsWith("Close panel", StringComparison.Ordinal));
    });

    [Fact]
    public Task Icon_CarriesTheDotOfAnError_ForAsLongAsSomethingIsBroken() => Headless.Run(() =>
    {
        var state = new OverlayState();
        state.SetVisible(true);
        using var tray = new TrayIconService(state, _updates.ViewModel);
        Assert.False(tray.ShowsError);

        tray.SetBroken(true);
        Assert.True(tray.ShowsError);

        tray.SetBroken(false);
        Assert.False(tray.ShowsError);
    });

    [Fact]
    public Task Icon_TellsOfNoError_WhileMeerkatIsHidden() => Headless.Run(() =>
    {
        // Hidden, the widgets rest, and what they said last may be over.
        var state = new OverlayState();
        state.SetVisible(true);
        using var icon = new FakeMenuBarIcon();
        using var tray = new TrayIconService(state, _updates.ViewModel, icon);
        tray.SetBroken(true);

        state.SetVisible(false);
        Assert.False(tray.ShowsError);
        Assert.False(icon.IsBroken);

        state.SetVisible(true);
        Assert.True(tray.ShowsError);
        Assert.True(icon.IsBroken);
    });

    [Fact]
    public Task Icon_TellsOfAnErrorRatherThanOfAnUpdate_AndOfTheUpdateAgainAfterwards() => Headless.Run(async () =>
    {
        var state = new OverlayState();
        state.SetVisible(true);
        using var tray = new TrayIconService(state, _updates.ViewModel);
        _updates.Feed.Latest = FakeReleaseFeed.CreateRelease("1.1.0");
        await _updates.Service.CheckAsync(userInitiated: false);
        Assert.True(tray.ShowsBadge);

        tray.SetBroken(true);
        Assert.True(tray.ShowsError);
        Assert.False(tray.ShowsBadge);

        // The menu still offers the update.
        Assert.Contains("Install update 1.1.0", Shown(tray));

        tray.SetBroken(false);
        Assert.True(tray.ShowsBadge);
    });

    [Fact]
    public Task MenuBarIcon_IsToldThatSomethingIsBroken() => Headless.Run(() =>
    {
        var state = new OverlayState();
        state.SetVisible(true);
        using var icon = new FakeMenuBarIcon();
        using var tray = new TrayIconService(state, _updates.ViewModel, icon);
        Assert.False(icon.IsBroken);

        tray.SetBroken(true);
        Assert.True(icon.IsBroken);

        tray.SetBroken(false);
        Assert.False(icon.IsBroken);
    });

    [Theory]
    [InlineData("meerkat-tray-light.ico", false)]
    [InlineData("meerkat-tray-dark.ico", false)]
    [InlineData("meerkat-tray-light.ico", true)]
    [InlineData("meerkat-tray-dark.ico", true)]
    public Task Badge_IsADotInTheTopRightCornerOfTheIcon(string fileName, bool ofAnError) => Headless.Run(() =>
    {
        var colour = ofAnError ? TrayIconService.Danger : TrayIconService.Accent;
        using var file = AssetLoader.Open(new Uri($"avares://Meerkat/Assets/{fileName}"));
        using var icon = TrayIconService.AddBadge(file, colour);
        using var png = new MemoryStream();
        icon.Save(png, new PngBitmapEncoderOptions());
        png.Position = 0;
        using var pixels = SKBitmap.Decode(png);

        var dot = pixels.GetPixel(pixels.Width - (pixels.Width / 5), pixels.Height / 5);
        Assert.Equal((colour.R, colour.G, colour.B, 0xFF), (dot.Red, dot.Green, dot.Blue, dot.Alpha));

        // The two marks are not to be taken for each other.
        Assert.NotEqual(TrayIconService.Accent, TrayIconService.Danger);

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

        public bool IsBroken { get; private set; }

        public PixelRectangle? Bounds => IsShown ? new PixelRectangle(1500, 0, 24, 24) : null;

        public void Click() => Clicked?.Invoke(this, EventArgs.Empty);

        public void Show() => IsShown = true;

        public void SetMenu(IReadOnlyList<MenuBarEntry> entries) => Entries = entries;

        public void SetBroken(bool isBroken) => IsBroken = isBroken;

        public void Dispose() => IsShown = false;
    }
}

namespace Meerkat.Platform.Windows.Tests;

/// <summary>Against the monitors of the computer the tests run on, of which the first is all a test can count on.</summary>
public sealed class WindowsMonitorNamesTests
{
    private readonly WindowsMonitorNames _names = new();

    // The primary monitor is the one the desktop starts on, wherever the others are.
    [Fact]
    public void Monitor_HasTheNameOfItsOutput()
    {
        var name = _names.NameAt(new PixelRectangle(0, 0, 200, 100));

        Assert.NotNull(name);
        Assert.StartsWith(@"\\.\DISPLAY", name, StringComparison.Ordinal);
    }

    [Fact]
    public void Name_IsTheSameWhateverPartOfTheMonitorIsAskedFor()
    {
        Assert.Equal(_names.NameAt(new PixelRectangle(0, 0, 200, 100)), _names.NameAt(new PixelRectangle(100, 50, 10, 10)));
    }

    [Fact]
    public void WhereNoMonitorIs_ThereIsNoName()
    {
        Assert.Null(_names.NameAt(new PixelRectangle(-900_000, -900_000, 200, 100)));
    }
}

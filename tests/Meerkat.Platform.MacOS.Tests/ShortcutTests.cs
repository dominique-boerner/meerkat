namespace Meerkat.Platform.MacOS.Tests;

public sealed class ShortcutTests
{
    [Theory]
    [InlineData("F1", 0x7A)]
    [InlineData("Space", 0x31)]
    [InlineData("Return", 0x24)]
    [InlineData("Left", 0x7B)]
    [InlineData("NumPad5", 0x57)]
    [InlineData("OemComma", 0x2B)]
    public void KeysThatAreTheSameOnEveryLayout_HaveTheirCode(string key, int code)
    {
        Assert.Equal((ushort)code, MacKeyCodes.Find(key));
    }

    [Fact]
    public void AKeyAMacDoesNotHave_HasNoCode()
    {
        Assert.Null(MacKeyCodes.Find("BrowserBack"));
    }

    [OnMacOSFact]
    public void Letters_AreWhereTheLayoutOfTheUserHasThem()
    {
        // Wherever the layout has them, every letter and digit is somewhere, and no two on the same key.
        var codes = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Select(key => MacKeyCodes.Find(key.ToString())).ToList();

        Assert.All(codes, code => Assert.NotNull(code));
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void TheWindowsKey_IsTheCommandKey()
    {
        Assert.True(ShortcutGesture.TryParse("Ctrl+Alt+Win+M", out var gesture));

        Assert.Equal(0x1000u | 0x0800u | 0x0100u, CarbonGlobalShortcuts.ToCarbon(gesture.Modifiers));
        Assert.Equal(0x0200u, CarbonGlobalShortcuts.ToCarbon(ShortcutModifiers.Shift));
    }
}

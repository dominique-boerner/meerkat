namespace Meerkat.Platform.Tests;

/// <summary>How a key combination is shown, which differs from how it is stored on a Mac only.</summary>
public sealed class ShortcutDisplayTests
{
    [Theory]
    [InlineData("Ctrl+Alt+M", "⌃⌥M")]
    [InlineData("Ctrl+Alt+Shift+Win+F5", "⌃⌥⇧⌘F5")]
    [InlineData("Win+Return", "⌘↩")]
    [InlineData("Alt+Left", "⌥←")]
    [InlineData("Ctrl+OemComma", "⌃,")]
    [InlineData("Ctrl+Space", "⌃Space")]
    public void OnAMac_ACombinationIsShownByTheSignsOnItsKeys(string stored, string shown)
    {
        Assert.Equal(shown, ShortcutDisplay.Format(stored, macSymbols: true));
    }

    [Theory]
    [InlineData("Ctrl+Alt+M")]
    [InlineData("Shift+Win+F5")]
    public void Elsewhere_ACombinationIsShownAsItIsStored(string stored)
    {
        Assert.Equal(stored, ShortcutDisplay.Format(stored, macSymbols: false));
    }

    [Theory]
    [InlineData("⌃⌥M", "Ctrl+Alt+M")]
    [InlineData("⌘↩", "Win+Return")]
    [InlineData("⌃⌥⇧⌘F5", "Ctrl+Alt+Shift+Win+F5")]
    [InlineData("Ctrl+Alt+M", "Ctrl+Alt+M")]
    public void WhatIsShown_IsReadBackAsTheSameCombination(string shown, string stored)
    {
        Assert.True(ShortcutDisplay.TryParse(shown, out var gesture));
        Assert.Equal(stored, gesture.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("M")]
    [InlineData("⌃")]
    [InlineData("not assigned")]
    public void WhatIsNoCombination_IsNotReadAsOne(string text)
    {
        Assert.False(ShortcutDisplay.TryParse(text, out _));
        Assert.Equal(text, ShortcutDisplay.Format(text, macSymbols: true));
    }

    [Fact]
    public void TheModifiersHeld_AreInTheOrderOfTheMenusOfMacOS()
    {
        var all = ShortcutModifiers.Meta | ShortcutModifiers.Shift | ShortcutModifiers.Alt | ShortcutModifiers.Control;

        Assert.Equal("⌃⌥⇧⌘", ShortcutDisplay.FormatModifiers(all, macSymbols: true));
        Assert.Equal("Ctrl+Alt+Shift+Win", ShortcutDisplay.FormatModifiers(all, macSymbols: false));
        Assert.Equal(string.Empty, ShortcutDisplay.FormatModifiers(ShortcutModifiers.None, macSymbols: true));
    }
}

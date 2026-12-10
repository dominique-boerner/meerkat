namespace Meerkat.Platform.Tests;

public sealed class ShortcutGestureTests
{
    [Theory]
    [InlineData("Ctrl+Alt+O", ShortcutModifiers.Control | ShortcutModifiers.Alt, "O")]
    [InlineData("ctrl + shift + f12", ShortcutModifiers.Control | ShortcutModifiers.Shift, "F12")]
    [InlineData("Win+5", ShortcutModifiers.Meta, "5")]
    public void TryParse_AcceptsModifiersAndKey(string text, ShortcutModifiers modifiers, string key)
    {
        Assert.True(ShortcutGesture.TryParse(text, out var gesture));
        Assert.Equal(modifiers, gesture.Modifiers);
        Assert.Equal(key, gesture.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("O")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Nope")]
    [InlineData("Hyper+O")]
    [InlineData("Ctrl+42")]
    public void TryParse_RejectsIncompleteOrUnknownGestures(string? text)
    {
        Assert.False(ShortcutGesture.TryParse(text, out _));
    }

    [Theory]
    [InlineData("M", ShortcutModifiers.Control | ShortcutModifiers.Alt, true)]
    [InlineData("F9", ShortcutModifiers.Shift, true)]
    [InlineData("M", ShortcutModifiers.None, false)]
    [InlineData("LeftCtrl", ShortcutModifiers.Control, false)]
    [InlineData("RWin", ShortcutModifiers.Meta | ShortcutModifiers.Alt, false)]
    [InlineData("None", ShortcutModifiers.Control, false)]
    [InlineData(null, ShortcutModifiers.Control, false)]
    public void TryCreate_NeedsAModifierAndARealKey(string? key, ShortcutModifiers modifiers, bool expected)
    {
        Assert.Equal(expected, ShortcutGesture.TryCreate(key, modifiers, out var gesture));
        if (expected)
        {
            Assert.Equal(modifiers, gesture.Modifiers);
            Assert.Equal(key, gesture.Key);
        }
    }

    // A key is stored under one name, so that the same combination is the same gesture however it was written.
    [Theory]
    [InlineData("Ctrl+D7", "Ctrl+7")]
    [InlineData("Ctrl+Enter", "Ctrl+Return")]
    [InlineData("alt+pagedown", "Alt+Next")]
    [InlineData("Control+Windows+oemcomma", "Ctrl+Win+OemComma")]
    public void AKey_HasOneNameWhateverItWasWrittenAs(string written, string stored)
    {
        Assert.True(ShortcutGesture.TryParse(written, out var gesture));
        Assert.True(ShortcutGesture.TryParse(stored, out var same));

        Assert.Equal(stored, gesture.ToString());
        Assert.Equal(same, gesture);
    }

    [Fact]
    public void FormatModifiers_ListsHeldModifiersInAFixedOrder()
    {
        Assert.Equal("Ctrl+Alt+Shift+Win", ShortcutGesture.FormatModifiers(ShortcutModifiers.Meta | ShortcutModifiers.Shift | ShortcutModifiers.Alt | ShortcutModifiers.Control));
        Assert.Equal("Alt", ShortcutGesture.FormatModifiers(ShortcutModifiers.Alt));
        Assert.Equal(string.Empty, ShortcutGesture.FormatModifiers(ShortcutModifiers.None));
    }

    [Fact]
    public void ToString_RoundTripsThroughTryParse()
    {
        Assert.True(ShortcutGesture.TryCreate("7", ShortcutModifiers.Control | ShortcutModifiers.Meta, out var gesture));

        Assert.Equal("Ctrl+Win+7", gesture.ToString());
        Assert.Equal("Ctrl+Alt+O", ShortcutGesture.Normalize("control + alt + o"));
        Assert.Equal("not a hotkey", ShortcutGesture.Normalize("not a hotkey"));
        Assert.True(ShortcutGesture.TryParse(gesture.ToString(), out var parsed));
        Assert.Equal(gesture, parsed);
    }

    // What is shown names the keys as the keyboard does. A Mac prints signs on them, and what the
    // settings file calls the Windows key is its Command key.
    [Theory]
    [InlineData("Ctrl+Alt+M", "Ctrl+Alt+M", "⌃⌥M")]
    [InlineData("control + alt + o", "Ctrl+Alt+O", "⌃⌥O")]
    [InlineData("Win+Shift+Space", "Shift+Win+Space", "⇧⌘Space")]
    [InlineData("Win+Shift+Alt+Ctrl+F5", "Ctrl+Alt+Shift+Win+F5", "⌃⌥⇧⌘F5")]
    [InlineData("not a hotkey", "not a hotkey", "not a hotkey")]
    public void WhatIsShown_NamesTheKeysAsTheKeyboardDoes(string stored, string elsewhere, string onMac)
    {
        Assert.Equal(elsewhere, ShortcutGesture.ToDisplayText(stored, onMac: false));
        Assert.Equal(onMac, ShortcutGesture.ToDisplayText(stored, onMac: true));

        // Without being told, it is the keyboard of this computer.
        Assert.Equal(OperatingSystem.IsMacOS() ? onMac : elsewhere, ShortcutGesture.ToDisplayText(stored));
    }

    [Fact]
    public void TheModifiersThatAreShown_AreReadyForTheKeyToFollow()
    {
        const ShortcutModifiers held = ShortcutModifiers.Control | ShortcutModifiers.Alt;

        Assert.Equal("Ctrl+Alt+", ShortcutGesture.DisplayModifiers(held, onMac: false));
        Assert.Equal("⌃⌥", ShortcutGesture.DisplayModifiers(held, onMac: true));
        Assert.Equal(string.Empty, ShortcutGesture.DisplayModifiers(ShortcutModifiers.None, onMac: false));
        Assert.Equal(string.Empty, ShortcutGesture.DisplayModifiers(ShortcutModifiers.None, onMac: true));
    }

    // What is shown is not what is stored: a settings file reads the same on every system.
    [Fact]
    public void WhatIsStored_KeepsItsNamesOnAMac()
    {
        Assert.True(ShortcutGesture.TryParse("Ctrl+Alt+M", out var gesture));

        Assert.Equal("⌃⌥M", gesture.ToDisplayText(onMac: true));
        Assert.Equal("Ctrl+Alt+M", gesture.ToString());
        Assert.False(ShortcutGesture.TryParse(gesture.ToDisplayText(onMac: true), out _));
    }

    [Fact]
    public void EveryKey_IsStoredUnderItsOwnName()
    {
        Assert.All(ShortcutKeys.All, key =>
        {
            Assert.True(ShortcutKeys.TryNormalize(key.ToLowerInvariant(), out var stored));
            Assert.Equal(key, stored);
        });
        Assert.Equal(ShortcutKeys.All.Count, ShortcutKeys.All.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}

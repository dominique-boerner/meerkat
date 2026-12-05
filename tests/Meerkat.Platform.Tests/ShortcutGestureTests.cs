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
        Assert.Equal("Ctrl+Alt+O", ShortcutGesture.ToDisplayText("control + alt + o"));
        Assert.Equal("not a hotkey", ShortcutGesture.ToDisplayText("not a hotkey"));
        Assert.True(ShortcutGesture.TryParse(gesture.ToString(), out var parsed));
        Assert.Equal(gesture, parsed);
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

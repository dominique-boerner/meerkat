using System.Windows.Input;
using Meerkat.Platform;
using Meerkat.Platform.Windows;

namespace Meerkat.Tests.Platform;

/// <summary>
/// Up to 1.18 a shortcut was stored with the name WPF has for its key. The settings of those versions
/// must mean the same keys now that the names are Meerkat's own.
/// </summary>
public sealed class ShortcutKeysTests
{
    private static readonly Key[] NotForShortcuts =
    [
        Key.None, Key.LineFeed, Key.System, Key.DeadCharProcessed,
        Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt, Key.LeftShift, Key.RightShift, Key.LWin, Key.RWin,
    ];

    public static TheoryData<string> NamesOfWpf => [.. Enum.GetNames<Key>()];

    [Theory]
    [MemberData(nameof(NamesOfWpf))]
    public void AKeyOfWpf_IsTheSameKeyUnderTheSameName(string name)
    {
        var key = Enum.Parse<Key>(name);
        if (NotForShortcuts.Contains(key))
        {
            Assert.False(ShortcutKeys.TryNormalize(name, out _));
            return;
        }

        Assert.True(ShortcutKeys.TryNormalize(name, out var stored));

        var storedBefore = key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();
        Assert.Equal(storedBefore, stored);
        Assert.Equal((uint)KeyInterop.VirtualKeyFromKey(key), VirtualKeys.Of(stored));
    }

    [Fact]
    public void TheModifiers_HaveTheValuesOfWpf()
    {
        Assert.Equal((int)ModifierKeys.Alt, (int)ShortcutModifiers.Alt);
        Assert.Equal((int)ModifierKeys.Control, (int)ShortcutModifiers.Control);
        Assert.Equal((int)ModifierKeys.Shift, (int)ShortcutModifiers.Shift);
        Assert.Equal((int)ModifierKeys.Windows, (int)ShortcutModifiers.Meta);
    }
}

namespace Meerkat.Platform.Windows.Tests;

/// <summary>
/// Up to 1.19 a shortcut was stored with the name WPF has for its key. The settings of those versions
/// must mean the same keys now that the names are Meerkat's own and WPF is gone.
/// </summary>
/// <remarks>
/// KeysOfWpf.tsv was written from WPF itself while Meerkat was still built on it: every name of
/// System.Windows.Input.Key, what a shortcut with that key was stored as, and the code Windows has for
/// it. A key a shortcut could not end in has "-" there.
/// </remarks>
public sealed class ShortcutKeysTests
{
    public static TheoryData<string, string, uint> KeysOfWpf
    {
        get
        {
            var keys = new TheoryData<string, string, uint>();
            foreach (var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "KeysOfWpf.tsv")))
            {
                var fields = line.Split('\t');
                keys.Add(fields[0], fields[1], uint.Parse(fields[2]));
            }

            return keys;
        }
    }

    [Theory]
    [MemberData(nameof(KeysOfWpf))]
    public void AKeyOfWpf_IsTheSameKeyUnderTheSameName(string name, string storedAs, uint code)
    {
        if (storedAs == "-")
        {
            Assert.False(ShortcutKeys.TryNormalize(name, out _));
            return;
        }

        Assert.True(ShortcutKeys.TryNormalize(name, out var stored));
        Assert.Equal(storedAs, stored);
        Assert.Equal(code, VirtualKeys.Of(stored));
    }

    // WPF gave the four modifiers the values Windows has for them, and the settings were read with those.
    [Fact]
    public void TheModifiers_HaveTheValuesOfWindows()
    {
        Assert.Equal(1, (int)ShortcutModifiers.Alt);
        Assert.Equal(2, (int)ShortcutModifiers.Control);
        Assert.Equal(4, (int)ShortcutModifiers.Shift);
        Assert.Equal(8, (int)ShortcutModifiers.Meta);
    }
}

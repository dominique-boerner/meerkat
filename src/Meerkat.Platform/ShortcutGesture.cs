using System.Diagnostics.CodeAnalysis;

namespace Meerkat.Platform;

[Flags]
public enum ShortcutModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,

    /// <summary>The key with the Windows logo, called Super on Linux.</summary>
    Meta = 8,
}

/// <summary>
/// A key combination such as Ctrl+Alt+O. It is made by <see cref="TryParse"/> or <see cref="TryCreate"/>
/// only, so that two of the same combination are always equal.
/// </summary>
public readonly record struct ShortcutGesture
{
    private static readonly Dictionary<string, ShortcutModifiers> ModifierNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = ShortcutModifiers.Control,
        ["Control"] = ShortcutModifiers.Control,
        ["Alt"] = ShortcutModifiers.Alt,
        ["Shift"] = ShortcutModifiers.Shift,
        ["Win"] = ShortcutModifiers.Meta,
        ["Windows"] = ShortcutModifiers.Meta,
    };

    private ShortcutGesture(ShortcutModifiers modifiers, string key)
    {
        Modifiers = modifiers;
        Key = key;
    }

    public ShortcutModifiers Modifiers { get; }

    /// <summary>One of <see cref="ShortcutKeys.All"/>.</summary>
    public string Key { get; }

    public static bool TryParse([NotNullWhen(true)] string? text, out ShortcutGesture gesture)
    {
        gesture = default;
        var parts = (text ?? string.Empty).Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Any(part => part.Length == 0))
        {
            return false;
        }

        var modifiers = ShortcutModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (!ModifierNames.TryGetValue(part, out var modifier))
            {
                return false;
            }

            modifiers |= modifier;
        }

        return TryCreate(parts[^1], modifiers, out gesture);
    }

    /// <summary>
    /// Builds a gesture from a key press. A global shortcut needs a modifier and a key that is not itself
    /// a modifier; anything else would fire during normal typing.
    /// </summary>
    public static bool TryCreate(string? keyName, ShortcutModifiers modifiers, out ShortcutGesture gesture)
    {
        if (modifiers == ShortcutModifiers.None || !ShortcutKeys.TryNormalize(keyName, out var key))
        {
            gesture = default;
            return false;
        }

        gesture = new ShortcutGesture(modifiers, key);
        return true;
    }

    /// <summary>The held modifiers as they are stored, e.g. "Ctrl+Alt"; empty when none is held.</summary>
    public static string FormatModifiers(ShortcutModifiers modifiers)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ShortcutModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(ShortcutModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(ShortcutModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(ShortcutModifiers.Meta))
        {
            parts.Add("Win");
        }

        return string.Join('+', parts);
    }

    /// <summary>
    /// The held modifiers as the user reads them, ready for the key to follow: "Ctrl+Alt+", and "⌃⌥" on a
    /// Mac. Empty when none is held.
    /// </summary>
    public static string DisplayModifiers(ShortcutModifiers modifiers) => DisplayModifiers(modifiers, OperatingSystem.IsMacOS());

    /// <param name="onMac">Whether the keyboard is the one of a Mac, whatever this computer is.</param>
    public static string DisplayModifiers(ShortcutModifiers modifiers, bool onMac)
    {
        if (!onMac)
        {
            return modifiers == ShortcutModifiers.None ? string.Empty : FormatModifiers(modifiers) + "+";
        }

        // The signs that are printed on the keys of a Mac, in the order its own menus list them. What is
        // stored as the Windows key is the Command key there, and Alt is the Option key.
        return string.Concat(
            modifiers.HasFlag(ShortcutModifiers.Control) ? "⌃" : string.Empty,
            modifiers.HasFlag(ShortcutModifiers.Alt) ? "⌥" : string.Empty,
            modifiers.HasFlag(ShortcutModifiers.Shift) ? "⇧" : string.Empty,
            modifiers.HasFlag(ShortcutModifiers.Meta) ? "⌘" : string.Empty);
    }

    /// <summary>Stored text under the names it is stored with; the raw text if it cannot be parsed.</summary>
    public static string Normalize(string storedText) =>
        TryParse(storedText, out var gesture) ? gesture.ToString() : storedText;

    /// <summary>Stored text as the user reads it; the raw text if it cannot be parsed.</summary>
    public static string ToDisplayText(string storedText) => ToDisplayText(storedText, OperatingSystem.IsMacOS());

    /// <param name="onMac">Whether the keyboard is the one of a Mac, whatever this computer is.</param>
    public static string ToDisplayText(string storedText, bool onMac) =>
        TryParse(storedText, out var gesture) ? gesture.ToDisplayText(onMac) : storedText;

    /// <summary>
    /// The combination as the user reads it. It names the keys as the keyboard does, which on a Mac are
    /// other names than the ones the settings file holds: Ctrl+Alt+O is ⌃⌥O there.
    /// </summary>
    public string ToDisplayText() => ToDisplayText(OperatingSystem.IsMacOS());

    /// <param name="onMac">Whether the keyboard is the one of a Mac, whatever this computer is.</param>
    public string ToDisplayText(bool onMac) => DisplayModifiers(Modifiers, onMac) + Key;

    /// <summary>The combination as it is stored, which <see cref="TryParse"/> reads again.</summary>
    public override string ToString() => $"{FormatModifiers(Modifiers)}+{Key}";
}

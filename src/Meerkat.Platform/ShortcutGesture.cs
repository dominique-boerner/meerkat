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

    /// <summary>The held modifiers as text, e.g. "Ctrl+Alt"; empty when none is held.</summary>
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

    /// <summary>Normalizes stored text for display; falls back to the raw text if it cannot be parsed.</summary>
    public static string ToDisplayText(string storedText) =>
        TryParse(storedText, out var gesture) ? gesture.ToString() : storedText;

    public override string ToString() => $"{FormatModifiers(Modifiers)}+{Key}";
}

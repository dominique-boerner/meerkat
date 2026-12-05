namespace Meerkat.Platform.Linux;

/// <summary>
/// A combination of keys as the desktop writes it. What Meerkat asks for follows the XDG "shortcuts"
/// specification, e.g. "CTRL+ALT+m": the modifiers, then the name xkbcommon has for the key. What the
/// desktop answers is a text for people, which is read as far as it reads like a combination.
/// </summary>
internal static class XdgShortcutTrigger
{
    private static readonly Dictionary<string, string> KeyNames = new(StringComparer.Ordinal)
    {
        ["Space"] = "space", ["Return"] = "Return", ["Tab"] = "Tab", ["Escape"] = "Escape", ["Back"] = "BackSpace",
        ["Delete"] = "Delete", ["Insert"] = "Insert", ["Home"] = "Home", ["End"] = "End", ["PageUp"] = "Prior",
        ["Next"] = "Next", ["Left"] = "Left", ["Right"] = "Right", ["Up"] = "Up", ["Down"] = "Down",
        ["Pause"] = "Pause", ["Snapshot"] = "Print", ["Scroll"] = "Scroll_Lock", ["Multiply"] = "KP_Multiply",
        ["Add"] = "KP_Add", ["Subtract"] = "KP_Subtract", ["Decimal"] = "KP_Decimal", ["Divide"] = "KP_Divide",
        ["OemPlus"] = "plus", ["OemComma"] = "comma", ["OemMinus"] = "minus", ["OemPeriod"] = "period",
    };

    // The desktops call the key with the logo by more than one name.
    private static readonly Dictionary<string, string> ModifierNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = "Ctrl", ["Control"] = "Ctrl", ["Alt"] = "Alt", ["Shift"] = "Shift",
        ["Meta"] = "Win", ["Super"] = "Win", ["Logo"] = "Win", ["Win"] = "Win",
    };

    /// <summary>Null for a key without a name that is sure to be right, such as one that depends on the layout.</summary>
    public static string? Format(ShortcutGesture gesture)
    {
        if (KeyName(gesture.Key) is not { } key)
        {
            return null;
        }

        var parts = new List<string>();
        if (gesture.Modifiers.HasFlag(ShortcutModifiers.Control))
        {
            parts.Add("CTRL");
        }

        if (gesture.Modifiers.HasFlag(ShortcutModifiers.Alt))
        {
            parts.Add("ALT");
        }

        if (gesture.Modifiers.HasFlag(ShortcutModifiers.Shift))
        {
            parts.Add("SHIFT");
        }

        if (gesture.Modifiers.HasFlag(ShortcutModifiers.Meta))
        {
            parts.Add("LOGO");
        }

        parts.Add(key);
        return string.Join('+', parts);
    }

    /// <summary>
    /// The combination a desktop describes, e.g. "Meta+Alt+M". Null where the text is not one Meerkat can
    /// read, which is common: the desktop writes it in the language of the user.
    /// </summary>
    public static ShortcutGesture? Read(string? description)
    {
        var parts = (description ?? string.Empty).Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        var modifiers = new List<string>();
        foreach (var part in parts[..^1])
        {
            if (!ModifierNames.TryGetValue(part, out var modifier))
            {
                return null;
            }

            modifiers.Add(modifier);
        }

        return ShortcutGesture.TryParse(string.Join('+', [.. modifiers, parts[^1]]), out var gesture) ? gesture : null;
    }

    private static string? KeyName(string key) => key switch
    {
        { Length: 1 } when char.IsAsciiLetter(key[0]) => key.ToLowerInvariant(),
        { Length: 1 } when char.IsAsciiDigit(key[0]) => key,
        _ when key.StartsWith("NumPad", StringComparison.Ordinal) => "KP_" + key["NumPad".Length..],
        _ when key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key.AsSpan(1), out _) => key,
        _ => KeyNames.GetValueOrDefault(key),
    };
}

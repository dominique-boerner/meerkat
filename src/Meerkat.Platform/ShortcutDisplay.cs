using System.Diagnostics.CodeAnalysis;

namespace Meerkat.Platform;

/// <summary>
/// How a key combination is shown to the user. In the settings file it is always written as
/// <see cref="ShortcutGesture.ToString"/> has it, "Ctrl+Alt+M", on every system. A Mac shows the symbols
/// printed on its keys instead, in the order its menus have them: "⌃⌥M".
/// </summary>
public static class ShortcutDisplay
{
    private const char Control = '⌃';
    private const char Option = '⌥';
    private const char Shift = '⇧';
    private const char Command = '⌘';

    // The keys macOS has a sign for; every other key goes by the name it is stored with.
    private static readonly Dictionary<string, string> MacKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Return"] = "↩", ["Escape"] = "⎋", ["Tab"] = "⇥", ["Back"] = "⌫", ["Delete"] = "⌦", ["Left"] = "←",
        ["Right"] = "→", ["Up"] = "↑", ["Down"] = "↓", ["PageUp"] = "⇞", ["Next"] = "⇟", ["Home"] = "↖",
        ["End"] = "↘", ["OemComma"] = ",", ["OemPeriod"] = ".", ["OemMinus"] = "-", ["OemPlus"] = "=",
        ["OemQuestion"] = "/", ["Oem1"] = ";", ["Oem3"] = "`", ["OemOpenBrackets"] = "[", ["Oem5"] = "\\",
        ["Oem6"] = "]", ["OemQuotes"] = "'",
    };

    private static readonly Dictionary<string, string> KeysOfMacSigns =
        MacKeys.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    /// <summary>Whether combinations are shown as a Mac shows them; that of the system unless a test says otherwise.</summary>
    public static bool UsesMacSymbols { get; set; } = OperatingSystem.IsMacOS();

    /// <summary>The combination as the user reads it on this system.</summary>
    public static string Format(ShortcutGesture gesture) => Format(gesture, UsesMacSymbols);

    public static string Format(ShortcutGesture gesture, bool macSymbols) => macSymbols
        ? FormatModifiers(gesture.Modifiers, macSymbols: true) + (MacKeys.GetValueOrDefault(gesture.Key) ?? gesture.Key)
        : gesture.ToString();

    /// <summary>Stored text as the user reads it; the text itself where it is no combination.</summary>
    public static string Format(string storedText) => Format(storedText, UsesMacSymbols);

    public static string Format(string storedText, bool macSymbols) =>
        ShortcutGesture.TryParse(storedText, out var gesture) ? Format(gesture, macSymbols) : storedText;

    /// <summary>The modifiers that are held, for a field that records a combination; empty when none is.</summary>
    public static string FormatModifiers(ShortcutModifiers modifiers) => FormatModifiers(modifiers, UsesMacSymbols);

    public static string FormatModifiers(ShortcutModifiers modifiers, bool macSymbols)
    {
        if (!macSymbols)
        {
            return ShortcutGesture.FormatModifiers(modifiers);
        }

        return string.Concat(
            modifiers.HasFlag(ShortcutModifiers.Control) ? Control : null,
            modifiers.HasFlag(ShortcutModifiers.Alt) ? Option : null,
            modifiers.HasFlag(ShortcutModifiers.Shift) ? Shift : null,
            modifiers.HasFlag(ShortcutModifiers.Meta) ? Command : null);
    }

    /// <summary>Reads a combination back from what the user reads, in either way of writing it.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out ShortcutGesture gesture)
    {
        if (ShortcutGesture.TryParse(text, out gesture))
        {
            return true;
        }

        var modifiers = ShortcutModifiers.None;
        var rest = (text ?? string.Empty).Trim();
        while (rest.Length > 1 && ModifierOf(rest[0]) is { } modifier)
        {
            modifiers |= modifier;
            rest = rest[1..];
        }

        return ShortcutGesture.TryCreate(KeysOfMacSigns.GetValueOrDefault(rest) ?? rest, modifiers, out gesture);
    }

    private static ShortcutModifiers? ModifierOf(char sign) => sign switch
    {
        Control => ShortcutModifiers.Control,
        Option => ShortcutModifiers.Alt,
        Shift => ShortcutModifiers.Shift,
        Command => ShortcutModifiers.Meta,
        _ => null,
    };
}

namespace Meerkat.Platform;

/// <summary>
/// The names a key has in a shortcut, as they are written in the settings file. They are the names
/// Meerkat has stored since its first version, so a file of an older version reads the same.
/// </summary>
public static class ShortcutKeys
{
    private static readonly string[] Names =
    [
        "Cancel", "Back", "Tab", "Clear", "Return", "Pause", "Capital", "KanaMode", "JunjaMode", "FinalMode",
        "HanjaMode", "Escape", "ImeConvert", "ImeNonConvert", "ImeAccept", "ImeModeChange", "Space", "PageUp",
        "Next", "End", "Home", "Left", "Up", "Right", "Down", "Select", "Print", "Execute", "Snapshot", "Insert",
        "Delete", "Help", "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "A", "B", "C", "D", "E", "F", "G", "H",
        "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z", "Apps", "Sleep",
        "NumPad0", "NumPad1", "NumPad2", "NumPad3", "NumPad4", "NumPad5", "NumPad6", "NumPad7", "NumPad8",
        "NumPad9", "Multiply", "Add", "Separator", "Subtract", "Decimal", "Divide", "F1", "F2", "F3", "F4", "F5",
        "F6", "F7", "F8", "F9", "F10", "F11", "F12", "F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21",
        "F22", "F23", "F24", "NumLock", "Scroll", "BrowserBack", "BrowserForward", "BrowserRefresh", "BrowserStop",
        "BrowserSearch", "BrowserFavorites", "BrowserHome", "VolumeMute", "VolumeDown", "VolumeUp",
        "MediaNextTrack", "MediaPreviousTrack", "MediaStop", "MediaPlayPause", "LaunchMail", "SelectMedia",
        "LaunchApplication1", "LaunchApplication2", "Oem1", "OemPlus", "OemComma", "OemMinus", "OemPeriod",
        "OemQuestion", "Oem3", "AbntC1", "AbntC2", "OemOpenBrackets", "Oem5", "Oem6", "OemQuotes", "Oem8",
        "OemBackslash", "ImeProcessed", "OemAttn", "OemFinish", "OemCopy", "DbeSbcsChar", "OemEnlw", "OemBackTab",
        "DbeNoRoman", "DbeEnterWordRegisterMode", "DbeEnterImeConfigureMode", "EraseEof", "Play", "DbeNoCodeInput",
        "NoName", "Pa1", "OemClear",
    ];

    // Names that were accepted as well and mean a key that is stored under another name.
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Enter"] = "Return", ["CapsLock"] = "Capital", ["HangulMode"] = "KanaMode", ["KanjiMode"] = "HanjaMode",
        ["Prior"] = "PageUp", ["PageDown"] = "Next", ["PrintScreen"] = "Snapshot", ["OemSemicolon"] = "Oem1",
        ["Oem2"] = "OemQuestion", ["OemTilde"] = "Oem3", ["Oem4"] = "OemOpenBrackets", ["OemPipe"] = "Oem5",
        ["OemCloseBrackets"] = "Oem6", ["Oem7"] = "OemQuotes", ["Oem102"] = "OemBackslash",
        ["DbeAlphanumeric"] = "OemAttn", ["DbeKatakana"] = "OemFinish", ["DbeHiragana"] = "OemCopy",
        ["OemAuto"] = "DbeSbcsChar", ["DbeDbcsChar"] = "OemEnlw", ["DbeRoman"] = "OemBackTab",
        ["Attn"] = "DbeNoRoman", ["CrSel"] = "DbeEnterWordRegisterMode", ["ExSel"] = "DbeEnterImeConfigureMode",
        ["DbeFlushString"] = "EraseEof", ["DbeCodeInput"] = "Play", ["Zoom"] = "DbeNoCodeInput",
        ["DbeDetermineString"] = "NoName", ["DbeEnterDialogConversionMode"] = "Pa1", ["D0"] = "0", ["D1"] = "1",
        ["D2"] = "2", ["D3"] = "3", ["D4"] = "4", ["D5"] = "5", ["D6"] = "6", ["D7"] = "7", ["D8"] = "8",
        ["D9"] = "9",
    };

    private static readonly Dictionary<string, string> Known =
        Names.ToDictionary(name => name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every key under the one name it is stored with.</summary>
    public static IReadOnlyList<string> All => Names;

    /// <summary>Gives the name a key is stored with, whatever the case or the alias it was written in.</summary>
    /// <returns>False for what is not a key a shortcut can end in, such as a modifier.</returns>
    public static bool TryNormalize(string? name, out string key)
    {
        if (name is not null && (Known.TryGetValue(name, out var known) || Aliases.TryGetValue(name, out known)))
        {
            key = known;
            return true;
        }

        key = string.Empty;
        return false;
    }
}

using System.Runtime.InteropServices;
using Meerkat.Platform.MacOS.Native;

namespace Meerkat.Platform.MacOS;

/// <summary>
/// The key codes of macOS for the names of <see cref="ShortcutKeys"/>. A key code names a place on the
/// keyboard, not a letter, so letters and digits are looked up in the keyboard layout the user types with:
/// on a German keyboard Z is where Y is on an American one.
/// </summary>
internal static class MacKeyCodes
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const ushort KeyActionDisplay = 3;
    private const uint NoDeadKeys = 1;

    // Keys that are in the same place and mean the same on every layout.
    private static readonly Dictionary<string, ushort> Fixed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Back"] = 0x33, ["Tab"] = 0x30, ["Clear"] = 0x47, ["Return"] = 0x24, ["Escape"] = 0x35, ["Space"] = 0x31,
        ["PageUp"] = 0x74, ["Next"] = 0x79, ["End"] = 0x77, ["Home"] = 0x73, ["Left"] = 0x7B, ["Up"] = 0x7E,
        ["Right"] = 0x7C, ["Down"] = 0x7D, ["Insert"] = 0x72, ["Help"] = 0x72, ["Delete"] = 0x75,
        ["NumPad0"] = 0x52, ["NumPad1"] = 0x53, ["NumPad2"] = 0x54, ["NumPad3"] = 0x55, ["NumPad4"] = 0x56,
        ["NumPad5"] = 0x57, ["NumPad6"] = 0x58, ["NumPad7"] = 0x59, ["NumPad8"] = 0x5B, ["NumPad9"] = 0x5C,
        ["Multiply"] = 0x43, ["Add"] = 0x45, ["Subtract"] = 0x4E, ["Decimal"] = 0x41, ["Divide"] = 0x4B,
        ["F1"] = 0x7A, ["F2"] = 0x78, ["F3"] = 0x63, ["F4"] = 0x76, ["F5"] = 0x60, ["F6"] = 0x61, ["F7"] = 0x62,
        ["F8"] = 0x64, ["F9"] = 0x65, ["F10"] = 0x6D, ["F11"] = 0x67, ["F12"] = 0x6F, ["F13"] = 0x69,
        ["F14"] = 0x6B, ["F15"] = 0x71, ["F16"] = 0x6A, ["F17"] = 0x40, ["F18"] = 0x4F, ["F19"] = 0x50,
        ["F20"] = 0x5A,
    };

    // Where a key is on an American keyboard, for a layout that does not say, and for the punctuation keys,
    // which the toolkit names by their place.
    private static readonly Dictionary<string, ushort> Ansi = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = 0x00, ["S"] = 0x01, ["D"] = 0x02, ["F"] = 0x03, ["H"] = 0x04, ["G"] = 0x05, ["Z"] = 0x06,
        ["X"] = 0x07, ["C"] = 0x08, ["V"] = 0x09, ["B"] = 0x0B, ["Q"] = 0x0C, ["W"] = 0x0D, ["E"] = 0x0E,
        ["R"] = 0x0F, ["Y"] = 0x10, ["T"] = 0x11, ["1"] = 0x12, ["2"] = 0x13, ["3"] = 0x14, ["4"] = 0x15,
        ["6"] = 0x16, ["5"] = 0x17, ["OemPlus"] = 0x18, ["9"] = 0x19, ["7"] = 0x1A, ["OemMinus"] = 0x1B,
        ["8"] = 0x1C, ["0"] = 0x1D, ["Oem6"] = 0x1E, ["O"] = 0x1F, ["U"] = 0x20, ["OemOpenBrackets"] = 0x21,
        ["I"] = 0x22, ["P"] = 0x23, ["L"] = 0x25, ["J"] = 0x26, ["OemQuotes"] = 0x27, ["K"] = 0x28,
        ["Oem1"] = 0x29, ["Oem5"] = 0x2A, ["OemComma"] = 0x2B, ["OemQuestion"] = 0x2C, ["N"] = 0x2D,
        ["M"] = 0x2E, ["OemPeriod"] = 0x2F, ["Oem3"] = 0x32, ["OemBackslash"] = 0x0A,
    };

    /// <summary>The key code for a key of a shortcut; null for a key a Mac keyboard does not have.</summary>
    public static ushort? Find(string key)
    {
        if (Fixed.TryGetValue(key, out var code))
        {
            return code;
        }

        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]) && FromLayout(char.ToLowerInvariant(key[0])) is { } typed)
        {
            return typed;
        }

        return Ansi.TryGetValue(key, out code) ? code : null;
    }

    /// <summary>The key that types this character without a modifier in the current layout.</summary>
    internal static ushort? FromLayout(char character)
    {
        try
        {
            var source = TISCopyCurrentKeyboardLayoutInputSource();
            if (source == 0)
            {
                return null;
            }

            try
            {
                var carbon = NativeLibrary.Load(Carbon);
                var property = CoreFoundation.Constant(carbon, "kTISPropertyUnicodeKeyLayoutData");
                var data = TISGetInputSourceProperty(source, property);
                if (data == 0)
                {
                    return null;
                }

                var layout = CFDataGetBytePtr(data);
                var keyboardType = LMGetKbdType();
                var buffer = new char[4];
                for (ushort code = 0; code < 128; code++)
                {
                    uint deadKeys = 0;
                    if (UCKeyTranslate(layout, code, KeyActionDisplay, 0, keyboardType, NoDeadKeys, ref deadKeys, buffer.Length, out var length, buffer) == 0
                        && length == 1
                        && char.ToLowerInvariant(buffer[0]) == character
                        && !IsKeypad(code))
                    {
                        return code;
                    }
                }

                return null;
            }
            finally
            {
                CoreFoundation.Release(source);
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    // The digits of the keypad type digits too, but a shortcut means those of the main block.
    private static bool IsKeypad(ushort code) => code is >= 0x41 and <= 0x5C && code is not (0x50 or 0x4F or 0x5A);

    [DllImport(Carbon)]
    private static extern nint TISCopyCurrentKeyboardLayoutInputSource();

    [DllImport(Carbon)]
    private static extern nint TISGetInputSourceProperty(nint source, nint key);

    [DllImport(Carbon)]
    private static extern byte LMGetKbdType();

    [DllImport(Carbon)]
    private static extern int UCKeyTranslate(
        nint layout,
        ushort keyCode,
        ushort keyAction,
        uint modifierKeyState,
        uint keyboardType,
        uint keyTranslateOptions,
        ref uint deadKeyState,
        nint maxStringLength,
        out nint actualStringLength,
        [Out] char[] unicodeString);

    [DllImport(CoreFoundation.Library)]
    private static extern nint CFDataGetBytePtr(nint data);
}

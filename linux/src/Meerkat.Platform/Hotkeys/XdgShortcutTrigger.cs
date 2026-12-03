using System.Windows.Input;
using Meerkat.App.Hotkeys;

namespace Meerkat.Platform.Hotkeys;

/// <summary>
/// Writes a combination of keys the way the XDG "shortcuts" specification does, e.g. "CTRL+ALT+m": the
/// modifiers, then the name xkbcommon has for the key.
/// </summary>
public static class XdgShortcutTrigger
{
    /// <summary>Null for a key without a name that is sure to be right, such as one that depends on the layout.</summary>
    public static string? Format(HotkeyGesture gesture)
    {
        if (KeyName(gesture.Key) is not { } key)
        {
            return null;
        }

        var parts = new List<string>();
        if (gesture.Modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("CTRL");
        }

        if (gesture.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("ALT");
        }

        if (gesture.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("SHIFT");
        }

        if (gesture.Modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("LOGO");
        }

        parts.Add(key);
        return string.Join('+', parts);
    }

    private static string? KeyName(Key key) => key switch
    {
        >= Key.A and <= Key.Z => key.ToString().ToLowerInvariant(),
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        >= Key.NumPad0 and <= Key.NumPad9 => $"KP_{(int)(key - Key.NumPad0)}",
        >= Key.F1 and <= Key.F24 => $"F{(int)(key - Key.F1) + 1}",
        Key.Space => "space",
        Key.Return => "Return",
        Key.Tab => "Tab",
        Key.Escape => "Escape",
        Key.Back => "BackSpace",
        Key.Delete => "Delete",
        Key.Insert => "Insert",
        Key.Home => "Home",
        Key.End => "End",
        Key.PageUp => "Prior",
        Key.PageDown => "Next",
        Key.Left => "Left",
        Key.Right => "Right",
        Key.Up => "Up",
        Key.Down => "Down",
        Key.Pause => "Pause",
        Key.PrintScreen => "Print",
        Key.Scroll => "Scroll_Lock",
        Key.Multiply => "KP_Multiply",
        Key.Add => "KP_Add",
        Key.Subtract => "KP_Subtract",
        Key.Decimal => "KP_Decimal",
        Key.Divide => "KP_Divide",
        Key.OemPlus => "plus",
        Key.OemComma => "comma",
        Key.OemMinus => "minus",
        Key.OemPeriod => "period",
        _ => null,
    };
}

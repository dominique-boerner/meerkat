using Meerkat.Platform;

namespace Meerkat.App.Overlay;

/// <summary>
/// What Meerkat tells about its shortcuts. It differs with who decides about the keys: where Meerkat
/// takes them itself, a shortcut without keys means that another program holds them, and the user picks
/// others in Meerkat. Where the system assigns them, it means that the system gave none, and its
/// settings are the place to change that.
/// </summary>
public static class ShortcutTexts
{
    /// <summary>How the keys of a shortcut are changed, for the settings.</summary>
    public static string Info(ShortcutAssignment assignment) => assignment == ShortcutAssignment.BySystem
        ? "Your desktop hands out the global shortcuts: it may ask you when Meerkat first wants them, and its settings are where the keys are changed. A field holds the combination Meerkat asks for. While Meerkat is hidden with its hotkey, nothing is polled."
        : "Click a field and press the new key combination. Esc keeps the current one. While Meerkat is hidden with its hotkey, nothing is polled.";

    /// <summary>The same in a line, for below the title of the page of the shortcuts.</summary>
    public static string Subtitle(ShortcutAssignment assignment) => assignment == ShortcutAssignment.BySystem
        ? "Keys that open Meerkat from any window. Your desktop hands them out; its settings are where the keys are changed."
        : "Keys that open Meerkat from any window. Click one to change it.";

    /// <summary>Null when every shortcut got its keys.</summary>
    /// <param name="failed">The combinations no shortcut got, as the user reads them.</param>
    public static string? Warning(IReadOnlyList<string> failed, ShortcutAssignment assignment) => failed.Count == 0
        ? null
        : assignment == ShortcutAssignment.BySystem
            ? $"{Title(failed, assignment)}: your desktop gave {It(failed)} no keys, or it offers no global shortcuts to applications."
            : $"{Title(failed, assignment)}; another application may already be using {It(failed)}.";

    /// <summary>The same in few words, for the title of a card.</summary>
    public static string Title(IReadOnlyList<string> failed, ShortcutAssignment assignment) => assignment == ShortcutAssignment.BySystem
        ? $"{string.Join(" and ", failed)} {(failed.Count == 1 ? "is" : "are")} not assigned"
        : $"{string.Join(" and ", failed)} could not be registered";

    /// <summary>What the user can do about it, below the title of a card.</summary>
    public static string Advice(IReadOnlyList<string> failed, ShortcutAssignment assignment) => assignment == ShortcutAssignment.BySystem
        ? $"Your desktop gave {It(failed)} no keys, or it offers no global shortcuts to applications. Its settings are where keys are assigned."
        : $"Another application may already be using {It(failed)}. Choose another combination in the settings.";

    private static string It(IReadOnlyList<string> failed) => failed.Count == 1 ? "it" : "them";
}

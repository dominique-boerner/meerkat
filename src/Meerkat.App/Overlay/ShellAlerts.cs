using Meerkat.Abstractions;
using Meerkat.Platform;

namespace Meerkat.App.Overlay;

/// <summary>
/// What Meerkat itself has to tell, as cards below the status bar like those of the widgets. A card
/// stays for as long as its reason does and can be put away, which a message of the system could not.
/// </summary>
public static class ShellAlerts
{
    // The sign of the settings: that is where both are put right.
    private const string Icon = "\uE713";

    /// <summary>Null when every shortcut got its combination.</summary>
    /// <param name="failed">The combinations no shortcut got, as the user reads them.</param>
    /// <param name="assignment">Who decides about the keys, which is who the card speaks of.</param>
    public static WidgetAlert? ForShortcuts(
        IReadOnlyList<string> failed,
        DateTimeOffset since,
        ShortcutAssignment assignment = ShortcutAssignment.ByApplication) => failed.Count == 0
        ? null
        : new WidgetAlert(
            WidgetSeverity.Warning,
            ShortcutTexts.Title(failed, assignment),
            ShortcutTexts.Advice(failed, assignment),
            since,
            Prominent: true,
            Icon);

    /// <summary>Null when every plugin works.</summary>
    /// <param name="failed">The names of the plugins that do not.</param>
    public static WidgetAlert? ForPlugins(IReadOnlyList<string> failed, DateTimeOffset since) => failed.Count == 0
        ? null
        : new WidgetAlert(
            WidgetSeverity.Warning,
            failed.Count == 1 ? $"The plugin {failed[0]} does not work" : $"{failed.Count} plugins do not work",
            failed.Count == 1 ? "The settings tell why." : $"{string.Join(", ", failed)}. The settings tell why.",
            since,
            Prominent: true,
            Icon);
}

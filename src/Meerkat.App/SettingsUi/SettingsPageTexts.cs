using Meerkat.Widgets.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Notes;
using Meerkat.Widgets.Server;
using Meerkat.Widgets.Services;

namespace Meerkat.App.SettingsUi;

/// <summary>
/// What the settings page of a widget of Meerkat is for, in a line below its title. A widget cannot
/// say this about itself yet, so the shell says it for those it ships with.
/// </summary>
public static class SettingsPageTexts
{
    /// <summary>Null for a widget the shell does not ship with.</summary>
    public static string? Of(string widgetId) => widgetId switch
    {
        DockerWidget.WidgetId => "Which containers Meerkat watches and when it warns you about images.",
        GitWidget.WidgetId => "Which repositories show their runs, pull requests and reviews.",
        ServerWidget.WidgetId => "When Meerkat warns you about full disks and failed services.",
        ServicesWidget.WidgetId => "Services you depend on, like GitHub or npm. A card appears when one is down.",
        NotesWidget.WidgetId => "Where your notes are stored and what happens to finished tasks.",
        _ => null,
    };
}

using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;

namespace Meerkat.App.SettingsUi;

/// <summary>Builds the settings page of a widget.</summary>
public static class WidgetSettingsPages
{
    /// <summary>
    /// The page, and what the widget says the page is for. A widget that describes its options gets the
    /// page the shell draws from them, and the page it may also draw by itself is not asked for; a
    /// widget that describes none is shown with its own. Null for a widget that has nothing to set.
    /// </summary>
    /// <param name="accounts">The accounts of the user, for a widget that asks for one among its options.</param>
    /// <param name="openUrl">Opens an address in the browser of the user, for an action that is a link.</param>
    public static (Control? View, string? Description) Create(IOverlayWidget widget, IMeerkatAccounts? accounts = null, Action<Uri>? openUrl = null)
    {
        if (widget.Settings is not { } described)
        {
            // Obsolete, and still what a plugin built before the contracts 2.4 has: its page is shown as it is.
#pragma warning disable CS0618
            return (widget.SettingsPage?.CreateView(), null);
#pragma warning restore CS0618
        }

        var page = new WidgetOptionsViewModel(described, accounts, openUrl);
        return (page.HasContent ? new WidgetOptionsView { DataContext = page } : null, described.Description);
    }
}

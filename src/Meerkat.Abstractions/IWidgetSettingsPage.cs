using Avalonia.Controls;

namespace Meerkat.Abstractions;

/// <summary>
/// A settings page a widget draws all by itself, as widgets did before the contracts 2.4. Such a page
/// is still shown, but it looks like no other: <see cref="IWidgetSettings"/> is the way to one that does.
/// </summary>
[Obsolete("Describe what can be set through IOverlayWidget.Settings instead, which Meerkat draws like its own pages. A page returned here is still shown.")]
public interface IWidgetSettingsPage
{
    /// <summary>
    /// Returns a fresh editor view that reflects the currently stored settings. There is no save button:
    /// the page stores every change as soon as it is complete and valid, and the widget follows at once.
    /// </summary>
    Control CreateView();
}

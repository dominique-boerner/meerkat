using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Widgets.Services.Checks;
using Meerkat.Widgets.Services.Views;

namespace Meerkat.Widgets.Services.Settings;

/// <summary>
/// What can be set about the Services widget: the services it watches, a list the widget draws itself.
/// Nothing is set for all services at once, so there are no options for the shell to draw.
/// </summary>
public sealed class ServicesSettingsPage(ServicesSettingsSource settingsSource, IServiceChecker checker) : IWidgetSettings
{
    // The page has no options that could change, so nobody needs to be told.
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public string Description => "Services you depend on, like GitHub or npm. A card appears when one is down.";

    public Control CreateSection()
    {
        // A service is stored the moment it is added, changed or removed; the form in between is only a draft.
        var viewModel = new ServicesSettingsPageViewModel(settingsSource.Current, checker);
        viewModel.Endpoints.CollectionChanged += (_, _) => settingsSource.Update(viewModel.ToSettings());
        return new ServicesSettingsView { DataContext = viewModel };
    }
}

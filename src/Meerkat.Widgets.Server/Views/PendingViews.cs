using Avalonia.Controls;

namespace Meerkat.Widgets.Server.Views;

/// <summary>
/// Stands in the place of a view that is not ported to Avalonia yet. The views of WPF lie next to this
/// file as the model and are not built; the port of a view replaces the class of its name here.
/// </summary>
public abstract class PendingView : ContentControl
{
    protected PendingView() => Content = "This view is not ported to Avalonia yet.";
}

public sealed class ServerWidgetView : PendingView;

public sealed class ServerHeaderView : PendingView;

public sealed class ServerSettingsView : PendingView;

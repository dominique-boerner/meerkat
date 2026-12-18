using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.App.Updates;

namespace Meerkat.App.Overlay;

public sealed record WidgetFailureViewModel(string Detail, ICommand RestartCommand, ICommand OpenLogCommand);

/// <summary>A widget's entry in the panel: its tab in the head and the page shown when it is selected.</summary>
public sealed partial class WidgetEntryViewModel(string id, string title, string icon) : ObservableObject
{
    [ObservableProperty]
    private object? _content;

    [ObservableProperty]
    private object? _headerContent;

    /// <summary>What the widget needs as the width of the panel, see <c>IOverlayWidget.MinimumPanelWidth</c>.</summary>
    public Func<double?>? MinimumWidth { get; set; }

    /// <summary>Whether the widget would have its page in full screen, see <c>IOverlayWidget.PrefersFullScreen</c>.</summary>
    public Func<bool>? PrefersFullScreen { get; set; }

    /// <summary>Set while the widget is suspended after an error; shown instead of its content.</summary>
    [ObservableProperty]
    private WidgetFailureViewModel? _failure;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>Highest severity among the widget's alerts; <see cref="WidgetSeverity.Ok"/> shows no badge.</summary>
    [ObservableProperty]
    private WidgetSeverity _badge;

    /// <summary>True while the user drags the tab to a new place in the head.</summary>
    [ObservableProperty]
    private bool _isDragging;

    /// <summary>
    /// The chips the widget has in the status bar. They are its tab, so that the bar can grow into the
    /// panel; a widget without any gets a tab with its title.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private IReadOnlyList<StatusChipViewModel> _chips = [];

    public bool HasStatus => Chips.Count > 0;

    public string Id { get; } = id;

    public string Title { get; } = title;

    public string Icon { get; } = icon;

    /// <summary>Takes over the chips; a tab that says the same is left alone.</summary>
    public void SetChips(IEnumerable<StatusChipViewModel> chips)
    {
        var updated = chips.ToList();
        if (!Chips.SequenceEqual(updated))
        {
            Chips = updated;
        }
    }
}

/// <summary>The line in the head between the tabs with chips and those without.</summary>
public sealed class TabSeparator
{
    private TabSeparator()
    {
    }

    public static TabSeparator Instance { get; } = new();
}

public sealed partial class PanelViewModel : ObservableObject
{
    [ObservableProperty]
    private WidgetEntryViewModel? _selectedWidget;

    /// <summary>True while there are tabs of both kinds, which a line sets apart.</summary>
    [ObservableProperty]
    private bool _hasBothKindsOfTabs;

    public event EventHandler? CloseRequested;

    public event EventHandler? SettingsRequested;

    /// <summary>Raised when the user has finished moving a tab, so that the new order can be kept.</summary>
    public event EventHandler? OrderChanged;

    /// <summary>Backs the update card; null where no update support is wired up.</summary>
    public UpdateViewModel? Update { get; init; }

    /// <summary>The widgets in the order the user gave them.</summary>
    public ObservableCollection<WidgetEntryViewModel> Widgets { get; } = [];

    /// <summary>
    /// The tabs of the widgets that have chips in the status bar. They come first and in the order of
    /// the bar, so that every chip stays in its place when the bar grows into the panel.
    /// </summary>
    public ObservableCollection<WidgetEntryViewModel> StatusTabs { get; } = [];

    /// <summary>The tabs of the widgets that report no status; they follow the others.</summary>
    public ObservableCollection<WidgetEntryViewModel> PlainTabs { get; } = [];

    /// <summary>
    /// What the head shows, in its order: the tabs of both kinds, with a <see cref="TabSeparator"/> between
    /// them while there are both. It is one list, so that the tabs can go on in another row anywhere.
    /// </summary>
    public ObservableCollection<object> Tabs { get; } = [];

    public void AddWidget(WidgetEntryViewModel widget)
    {
        Widgets.Add(widget);
        widget.PropertyChanged += OnWidgetChanged;
        ArrangeTabs();
        if (SelectedWidget is null)
        {
            Select(widget);
        }
    }

    /// <summary>Moves a tab to another place among all widgets. Returns false if it already is there.</summary>
    public bool MoveWidget(WidgetEntryViewModel widget, int index)
    {
        var current = Widgets.IndexOf(widget);
        index = Math.Clamp(index, 0, Math.Max(0, Widgets.Count - 1));
        if (current < 0 || current == index)
        {
            return false;
        }

        Widgets.Move(current, index);
        ArrangeTabs();
        return true;
    }

    /// <summary>Moves a tab to the place of another one, which makes room. Returns false if nothing moved.</summary>
    public bool MoveWidget(WidgetEntryViewModel widget, WidgetEntryViewModel target) =>
        Widgets.IndexOf(target) is >= 0 and var index && MoveWidget(widget, index);

    public void CommitOrder() => OrderChanged?.Invoke(this, EventArgs.Empty);

    public void RemoveWidget(WidgetEntryViewModel widget)
    {
        Widgets.Remove(widget);
        widget.PropertyChanged -= OnWidgetChanged;
        ArrangeTabs();
        widget.IsSelected = false;
        if (SelectedWidget == widget)
        {
            SelectedWidget = null;
            if (Widgets.Count > 0)
            {
                Select(Widgets[0]);
            }
        }
    }

    private void OnWidgetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WidgetEntryViewModel.HasStatus) && sender is WidgetEntryViewModel widget)
        {
            // A tab looks different once its widget has chips, or has none any more, so it is made anew.
            if (widget.HasStatus != StatusTabs.Contains(widget))
            {
                Tabs.Remove(widget);
            }

            ArrangeTabs();
        }
    }

    private void ArrangeTabs()
    {
        Arrange(StatusTabs, Widgets.Where(widget => widget.HasStatus));
        Arrange(PlainTabs, Widgets.Where(widget => !widget.HasStatus));
        HasBothKindsOfTabs = StatusTabs.Count > 0 && PlainTabs.Count > 0;
        object[] separator = HasBothKindsOfTabs ? [TabSeparator.Instance] : [];
        Arrange(Tabs, [.. StatusTabs, .. separator, .. PlainTabs]);
    }

    // Tabs that stay are moved, not made anew: one of them may be the one the user is dragging.
    private static void Arrange<T>(ObservableCollection<T> tabs, IEnumerable<T> items)
        where T : class
    {
        var wanted = items.ToList();
        for (var index = tabs.Count - 1; index >= 0; index--)
        {
            if (!wanted.Contains(tabs[index]))
            {
                tabs.RemoveAt(index);
            }
        }

        for (var index = 0; index < wanted.Count; index++)
        {
            var current = tabs.IndexOf(wanted[index]);
            if (current < 0)
            {
                tabs.Insert(index, wanted[index]);
            }
            else if (current != index)
            {
                tabs.Move(current, index);
            }
        }
    }

    [RelayCommand]
    private void Select(WidgetEntryViewModel widget)
    {
        foreach (var candidate in Widgets)
        {
            candidate.IsSelected = candidate == widget;
        }

        SelectedWidget = widget;
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);
}

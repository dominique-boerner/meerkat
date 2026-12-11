using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;

namespace Meerkat.App.Overlay;

/// <param name="IsAcknowledged">
/// True when the user has put away every card behind the chip. The problem is still there, so the chip
/// keeps its colour, but as an outline: filled means news, outlined means known.
/// </param>
/// <param name="WidgetId">The widget the chip speaks for; its page opens when the chip is clicked.</param>
public sealed record StatusChipViewModel(string Label, string Summary, WidgetSeverity Severity, bool IsAcknowledged = false, string? WidgetId = null);

/// <param name="WidgetId">The widget that reported the alert; its page opens when the card is clicked.</param>
/// <param name="Key">Identifies the alert for as long as it says the same thing; a card that was put away is remembered by it.</param>
/// <param name="Icon">A glyph that tells what the alert is about; its colour tells how grave it is.</param>
public sealed record AlertCardViewModel(
    string Title,
    string Detail,
    string AgeText,
    string? WidgetId = null,
    WidgetSeverity Severity = WidgetSeverity.Error,
    string Key = "",
    string Icon = "",
    WidgetAlertAction? Action = null)
{
    public bool HasAction => Action is not null;
}

public sealed record StatusCardViewModel(WidgetStatusCard Card, string? WidgetId = null);

/// <summary>What one widget currently reports to the shell.</summary>
/// <param name="AdditionalStatuses">Further entries of the widget in the status bar, shown right after <paramref name="Status"/>.</param>
/// <param name="Icon">The glyph of the widget, used for alerts that bring none of their own.</param>
public sealed record WidgetSnapshot(
    WidgetStatus? Status,
    IReadOnlyList<WidgetAlert> Alerts,
    WidgetStatusCard? Card = null,
    string? WidgetId = null,
    IReadOnlyList<WidgetStatus>? AdditionalStatuses = null,
    string? Icon = null);

/// <summary>
/// Backs the always-visible status bar: a chip per widget entry, plus a card for every error. Warnings are
/// only counted, because the bar must stay small enough to ignore while everything works.
/// </summary>
public sealed partial class StatusBarViewModel : ObservableObject
{
    public const int MaxAlertCards = 3;

    /// <summary>Stands in the place of the id of a widget for what the shell itself reports.</summary>
    public const string ShellId = "meerkat:shell";

    // What a card shows when neither its alert nor its widget says what it is about.
    private const string FallbackIcon = "";

    // Cards the user put away, with the time they return on their own; null keeps a card away for as long
    // as its alert says the same thing.
    private readonly Dictionary<string, DateTimeOffset?> _hidden = [];
    private (IReadOnlyList<WidgetSnapshot> Reports, DateTimeOffset Now, string PanelHotkeyText, string? Notice)? _lastUpdate;

    // The alerts the card of the rest counts: what it puts away when it is put away.
    private IReadOnlyList<string> _counted = [];

    /// <summary>Whether Meerkat stays above the windows of other applications, which the pin on the bar says and changes.</summary>
    [ObservableProperty]
    private bool _isPinned = true;

    [ObservableProperty]
    private string? _moreHintsCount;

    [ObservableProperty]
    private string _moreHintsText = string.Empty;

    [ObservableProperty]
    private bool _hasAlerts;

    /// <summary>Shown when the pointer rests on the logo; the bar itself does not advertise the hotkey.</summary>
    [ObservableProperty]
    private string _detailsToolTip = string.Empty;

    /// <summary>A message from the shell itself, e.g. a pending update.</summary>
    [ObservableProperty]
    private string? _notice;

    public ObservableCollection<StatusChipViewModel> Chips { get; } = [];

    /// <summary>The pointer is on the bar, which shows every source for as long. Set by the window.</summary>
    [ObservableProperty]
    private bool _isUnfolded;

    /// <summary>The user wants every source in the bar at all times, as it was before the bar folded.</summary>
    [ObservableProperty]
    private bool _alwaysShowAllSources;

    /// <summary>
    /// What the bar draws: one entry for each widget that reports, of which the folded bar shows those
    /// that are not fine. <see cref="Chips"/> stays what the widgets report, which the panel has as its tabs.
    /// </summary>
    public ObservableCollection<BarChipViewModel> Sources { get; } = [];

    /// <summary>Says in the folded bar that every source is fine.</summary>
    public BarSummaryViewModel Summary { get; } = new();

    /// <summary>
    /// True while no widget reports a status, such as with every widget switched off or none set up:
    /// the bar says so instead of standing there empty.
    /// </summary>
    [ObservableProperty]
    private bool _isWatchingNothing;

    public ObservableCollection<AlertCardViewModel> Alerts { get; } = [];

    /// <summary>Every alert that has a card now, or gets one once there is room for it, the gravest first.</summary>
    public IReadOnlyList<AlertCardViewModel> DueCards { get; private set; } = [];

    /// <summary>
    /// Whether a widget reports an error, in its chip or as an alert. A card that was put away changes
    /// nothing about it: its chip keeps its colour for as long as the error lasts, and so does this.
    /// </summary>
    public bool IsBroken { get; private set; }

    /// <summary>What widgets keep in view on the user's request, shown below everything that reports a problem.</summary>
    public ObservableCollection<StatusCardViewModel> Cards { get; } = [];

    /// <summary>Raised when a card was clicked, with the id of the widget whose page should be shown, if any.</summary>
    public event EventHandler<string?>? WidgetRequested;

    /// <summary>Raised when the button of a card was clicked, for the shell to run what the card offers.</summary>
    public event EventHandler<AlertCardViewModel>? ActionRequested;

    /// <summary>Raised when the bar itself was clicked.</summary>
    public event EventHandler? PanelToggleRequested;

    /// <summary>Raised when the gear on the bar was clicked.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>Raised when the pin was clicked: Meerkat is to stay in front, or no longer.</summary>
    public event EventHandler? PinToggleRequested;

    /// <summary>Raised when the cards the user put away changed, for the shell to remember them.</summary>
    public event EventHandler? HiddenAlertsChanged;

    public IReadOnlyDictionary<string, DateTimeOffset?> HiddenAlerts => _hidden;

    /// <summary>A card is the same card as long as the same widget says the same thing in its title.</summary>
    public static string GetAlertKey(string? widgetId, WidgetAlert alert) => $"{widgetId}|{alert.Title}";

    /// <summary>Takes over the cards that were put away in an earlier session.</summary>
    public void SetHiddenAlerts(IReadOnlyDictionary<string, DateTimeOffset?> hidden)
    {
        _hidden.Clear();
        foreach (var (key, until) in hidden)
        {
            _hidden[key] = until;
        }
    }

    public void Update(IReadOnlyList<WidgetSnapshot> reports, DateTimeOffset now, string panelHotkeyText, string? notice)
    {
        _lastUpdate = (reports, now, panelHotkeyText, notice);
        ForgetWhatIsOver(reports, now);

        Replace(Chips, reports.SelectMany(report =>
        {
            var isAcknowledged = IsAcknowledged(report);
            return new[] { report.Status }.Concat(report.AdditionalStatuses ?? []).OfType<WidgetStatus>().Select(status =>
                new StatusChipViewModel(status.Label, status.Summary, status.Severity, isAcknowledged && status.Severity != WidgetSeverity.Ok, report.WidgetId));
        }));

        ArrangeBar();

        Replace(Cards, reports.Where(report => report.Card is not null).Select(report => new StatusCardViewModel(report.Card!, report.WidgetId)));

        var alerts = reports.SelectMany(report => report.Alerts.Select(alert => (Alert: alert, Report: report))).ToList();

        // Errors always get a card, warnings only if their widget asks for it; errors come first.
        // A card that was put away is gone from the bar only: its chip keeps its colour and the panel still tells.
        var errors = alerts
            .Where(entry => IsCardWorthy(entry.Alert) && !_hidden.ContainsKey(GetAlertKey(entry.Report.WidgetId, entry.Alert)))
            .OrderByDescending(entry => entry.Alert.Severity)
            .ThenBy(entry => entry.Alert.Since)
            .ToList();
        DueCards = [.. errors.Select(entry => new AlertCardViewModel(
            entry.Alert.Title,
            entry.Alert.Detail,
            FormatAge(now - entry.Alert.Since),
            entry.Report.WidgetId,
            entry.Alert.Severity,
            GetAlertKey(entry.Report.WidgetId, entry.Alert),
            entry.Alert.Icon ?? entry.Report.Icon ?? FallbackIcon,
            entry.Alert.Action))];
        Replace(Alerts, DueCards.Take(MaxAlertCards));

        // What found no card of its own is counted on one card, which can be put away like the others.
        var hiddenErrors = errors.Count - Alerts.Count;
        var hints = alerts
            .Where(entry => !IsCardWorthy(entry.Alert))
            .Select(entry => GetAlertKey(entry.Report.WidgetId, entry.Alert))
            .Where(key => !_hidden.ContainsKey(key))
            .ToList();
        var warnings = hints.Count;
        _counted = [.. DueCards.Skip(Alerts.Count).Select(card => card.Key), .. hints];
        MoreHintsCount = hiddenErrors + warnings > 0 ? $"+{hiddenErrors + warnings}" : null;
        MoreHintsText = (hiddenErrors, warnings) switch
        {
            (0, 1) => "more hint – only in the panel",
            (0, _) => "more hints – only in the panel",
            _ => "more – see the panel",
        };

        HasAlerts = alerts.Count > 0;
        IsBroken = Chips.Any(chip => chip.Severity == WidgetSeverity.Error)
            || alerts.Any(entry => entry.Alert.Severity == WidgetSeverity.Error);
        DetailsToolTip = $"Details ({panelHotkeyText})";
        Notice = notice;
    }

    partial void OnIsUnfoldedChanged(bool value) => ArrangeBar();

    partial void OnAlwaysShowAllSourcesChanged(bool value) => ArrangeBar();

    /// <summary>
    /// Brings <see cref="Sources"/> in line with what is reported. An entry is kept for as long as its
    /// source reports, and moved rather than made anew, so that the bar can show the change as a movement.
    /// </summary>
    private void ArrangeBar()
    {
        var content = BarChips.Arrange(BarChips.Merge([.. Chips]), AlwaysShowAllSources, IsUnfolded);
        var shown = content.Shown.Select(source => source.Key).ToHashSet();
        var reporting = content.Sources.Select(source => source.Key).ToHashSet();
        for (var index = Sources.Count - 1; index >= 0; index--)
        {
            if (!reporting.Contains(Sources[index].Key))
            {
                Sources.RemoveAt(index);
            }
        }

        for (var index = 0; index < content.Sources.Count; index++)
        {
            var source = content.Sources[index];
            var chip = Sources.FirstOrDefault(known => known.Key == source.Key);
            if (chip is null)
            {
                chip = new BarChipViewModel(source.Key) { IsShown = shown.Contains(source.Key) };
                Sources.Insert(index, chip);
            }
            else
            {
                // Only a source that was something else before has turned to an error.
                chip.Pulses = source.Severity == WidgetSeverity.Error && (chip.Pulses || chip.Severity != WidgetSeverity.Error);
                var at = Sources.IndexOf(chip);
                if (at != index)
                {
                    Sources.Move(at, index);
                }
            }

            chip.Label = source.Label;
            chip.Summary = source.Summary;
            chip.Severity = source.Severity;
            chip.IsAcknowledged = source.IsAcknowledged;
            chip.WidgetId = source.WidgetId;

            // Last, and after the move: a chip that leaves the count for its own place grows there.
            chip.IsShown = shown.Contains(source.Key);
        }

        // While the chip fades it keeps what it said last.
        if (content.Summary is { } summary)
        {
            Summary.Text = summary.Text;
            Summary.Description = summary.Description;
        }

        Summary.IsShown = content.Summary is not null;
        IsWatchingNothing = content.Sources.Count == 0;
    }

    public static string FormatAge(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        return age switch
        {
            { TotalHours: < 1 } => $"{(int)age.TotalMinutes} min ago",
            { TotalDays: < 1 } => $"{(int)age.TotalHours} h ago",
            _ => $"{(int)age.TotalDays} d ago",
        };
    }

    [RelayCommand]
    private void OpenWidget(string? widgetId) => WidgetRequested?.Invoke(this, widgetId);

    [RelayCommand]
    private void OpenAlert(AlertCardViewModel card) => WidgetRequested?.Invoke(this, card.WidgetId);

    [RelayCommand]
    private void RunAlertAction(AlertCardViewModel card)
    {
        if (card.Action is not null)
        {
            ActionRequested?.Invoke(this, card);
        }
    }

    [RelayCommand]
    private void TogglePanel() => PanelToggleRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void TogglePin() => PinToggleRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Puts a card away until its alert has something new to say.</summary>
    [RelayCommand]
    private void DismissAlert(AlertCardViewModel card) => Hide(card, until: null);

    /// <summary>Puts a card away for an hour, whatever happens in between.</summary>
    [RelayCommand]
    private void MuteAlertForAnHour(AlertCardViewModel card) => Hide(card, (_lastUpdate?.Now ?? DateTimeOffset.Now).AddHours(1));

    /// <summary>Puts a card away for the rest of the day.</summary>
    [RelayCommand]
    private void MuteAlertUntilTomorrow(AlertCardViewModel card)
    {
        var now = _lastUpdate?.Now ?? DateTimeOffset.Now;
        Hide(card, new DateTimeOffset(now.Date.AddDays(1), now.Offset));
    }

    /// <summary>
    /// Puts away the card that counts what has no card of its own: every hint and every error it counts,
    /// each until it is over. What comes after is counted anew, so the card returns with news only.
    /// </summary>
    [RelayCommand]
    private void DismissMoreHints()
    {
        if (_counted.Count == 0)
        {
            return;
        }

        foreach (var key in _counted)
        {
            _hidden[key] = null;
        }

        if (_lastUpdate is { } last)
        {
            Update(last.Reports, last.Now, last.PanelHotkeyText, last.Notice);
        }

        HiddenAlertsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Puts away every card that is shown, also those that found no room below the bar; returns how many.</summary>
    public int DismissAllAlerts()
    {
        if (_lastUpdate is not { } last)
        {
            return 0;
        }

        var keys = last.Reports
            .SelectMany(report => report.Alerts.Where(IsCardWorthy).Select(alert => GetAlertKey(report.WidgetId, alert)))
            .Where(key => !_hidden.ContainsKey(key))
            .Distinct()
            .ToList();
        foreach (var key in keys)
        {
            _hidden[key] = null;
        }

        if (keys.Count > 0)
        {
            Update(last.Reports, last.Now, last.PanelHotkeyText, last.Notice);
            HiddenAlertsChanged?.Invoke(this, EventArgs.Empty);
        }

        return keys.Count;
    }

    private static bool IsCardWorthy(WidgetAlert alert) => alert.Severity == WidgetSeverity.Error || alert.Prominent;

    /// <summary>Whether the widget has cards to show and the user has put every one of them away.</summary>
    private bool IsAcknowledged(WidgetSnapshot report)
    {
        var cards = report.Alerts.Where(IsCardWorthy).ToList();
        return cards.Count > 0 && cards.All(alert => _hidden.ContainsKey(GetAlertKey(report.WidgetId, alert)));
    }

    private void Hide(AlertCardViewModel card, DateTimeOffset? until)
    {
        _hidden[card.Key] = until;
        if (_lastUpdate is { } last)
        {
            Update(last.Reports, last.Now, last.PanelHotkeyText, last.Notice);
        }

        HiddenAlertsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// A card whose time is up returns, and an alert that is over is forgotten, so that it shows again
    /// should it come back. Only widgets that have reported are judged: right after the start none has,
    /// and nothing may be forgotten then.
    /// </summary>
    private void ForgetWhatIsOver(IReadOnlyList<WidgetSnapshot> reports, DateTimeOffset now)
    {
        // The shell always knows what it has to tell, also when that is nothing.
        var reporting = reports
            .Where(report => report.Status is not null || report.Alerts.Count > 0 || report.WidgetId == ShellId)
            .ToList();
        var current = reporting.SelectMany(report => report.Alerts.Select(alert => GetAlertKey(report.WidgetId, alert))).ToHashSet();
        var prefixes = reporting.Select(report => $"{report.WidgetId}|").ToList();
        var over = _hidden
            .Where(entry => entry.Value <= now
                || (!current.Contains(entry.Key) && prefixes.Any(prefix => entry.Key.StartsWith(prefix, StringComparison.Ordinal))))
            .Select(entry => entry.Key)
            .ToList();
        if (over.Count == 0)
        {
            return;
        }

        foreach (var key in over)
        {
            _hidden.Remove(key);
        }

        HiddenAlertsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        var updated = items.ToList();

        // The bar is refreshed often; leaving an unchanged list alone avoids needless redraws.
        if (collection.SequenceEqual(updated))
        {
            return;
        }

        collection.Clear();
        foreach (var item in updated)
        {
            collection.Add(item);
        }
    }
}

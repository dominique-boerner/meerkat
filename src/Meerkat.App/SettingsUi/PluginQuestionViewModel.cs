using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Plugins;
using Meerkat.Platform.Plugins;

namespace Meerkat.App.SettingsUi;

/// <summary>A line of the question: something the plugin can do.</summary>
/// <param name="IsNew">True for what the version that is installed could not do.</param>
public sealed record PluginAbilityLine(string Text, string? Detail, string Chip, bool IsSensitive, bool IsNew, string Evidence)
{
    public bool HasDetail => Detail is not null;

    /// <summary>What told Meerkat so, a line for the code of the plugin and one for its libraries.</summary>
    public IReadOnlyList<Meerkat.App.Plugins.AbilitySource> Sources { get; init; } = [];

    /// <summary>Every type and member that was found.</summary>
    public string Full { get; init; } = string.Empty;
}

/// <summary>
/// What Meerkat asks before it puts a plugin in place: where it is from, and what its code can do.
/// It is what Meerkat found, not what the plugin is allowed: nothing here can be switched off, and
/// the plugin runs with the rights of the user whatever it says.
/// </summary>
public sealed partial class PluginQuestionViewModel : ObservableObject
{
    // Answered on the UI thread, and what waits for it goes on there at once: nothing is left for another thread to finish later.
    private readonly TaskCompletionSource<bool> _answer = new();
    private readonly Action _open;
    private readonly IReadOnlyList<PluginAbilityLine> _all;


    /// <param name="name">What the plugin is called.</param>
    /// <param name="found">What was found in the code that was fetched.</param>
    /// <param name="installed">What is found in the version that is installed; null for a plugin that is not, and then everything is asked.</param>
    /// <param name="open">Opens the repository of the plugin.</param>
    public PluginQuestionViewModel(string name, string? version, string author, string? repository, PluginFindings found, PluginFindings? installed, Action open)
    {
        _open = open;
        IsUpdate = installed is not null;
        WasRead = found.WasRead;
        Title = IsUpdate ? $"Update “{name}”{(version is null ? null : " to " + version)}?" : $"Install “{name}”?";
        Byline = IsUpdate || version is null ? author : $"{author} · {version}";
        Repository = repository;

        var added = installed is null ? null : PluginAbilities.NewIn(found, installed);
        _all =
        [
            .. PluginAbilities.Of(found).Select(ability => new PluginAbilityLine(
                ability.Ability.Text,
                ability.Ability.Detail,
                ability.Ability.Chip,
                ability.Ability.IsSensitive,
                added?.Contains(ability.Ability.Id) == true,
                ability.Evidence) { Sources = ability.Sources, Full = ability.Full }),
        ];
        Details = _all;
        IsNeeded = installed is null || PluginAbilities.CanDoMore(found, installed);
    }

    /// <summary>True for a plugin that is installed in an earlier version: only what is new is asked then.</summary>
    public bool IsUpdate { get; }

    /// <summary>True while the types and members that were found are shown.</summary>
    public bool ShowsDetails { get; private set; }

    /// <summary>True once an update shows everything the plugin can do, and not only what is new.</summary>
    public bool ShowsAll { get; private set; }

    /// <summary>False if the code could not be read; nothing is known of what the plugin can do then.</summary>
    public bool WasRead { get; }

    public string Title { get; }

    /// <summary>Who it is from and, for a plugin that is not installed yet, which version.</summary>
    public string Byline { get; }

    /// <summary>Where its source lies, shown as a link; null where the list names none.</summary>
    public string? Repository { get; }

    public bool HasRepository => Repository is not null;

    /// <summary>The repository as it is read: without "https://".</summary>
    public string? RepositoryText => Repository?.Replace("https://", string.Empty, StringComparison.OrdinalIgnoreCase).TrimEnd('/');

    /// <summary>
    /// True if the question has to be asked. An update that can do no more than the version that is
    /// installed is not asked about; a plugin that is new always is. An update that is fetched
    /// without a click goes by the same rule, <see cref="PluginAbilities.CanDoMore"/>.
    /// </summary>
    public bool IsNeeded { get; }

    public string Intro => !WasRead
        ? "Meerkat could not check its code, so it cannot say what this plugin can do."
        : IsUpdate ? "This version can do more than the one you have:"
        : _all.Count == 0 ? "Meerkat checked its code and found nothing of what it looks for."
        : "Meerkat checked its code. It can:";

    /// <summary>What reaches for sign-ins, machines, the system or what the user wrote.</summary>
    public IReadOnlyList<PluginAbilityLine> Sensitive => [.. Shown.Where(line => line.IsSensitive)];

    /// <summary>What nearly every plugin does.</summary>
    public IReadOnlyList<PluginAbilityLine> Quiet => [.. Shown.Where(line => !line.IsSensitive)];

    public bool HasSensitive => Sensitive.Count > 0;

    public bool HasQuiet => Quiet.Count > 0;

    /// <summary>True where a line divides the two.</summary>
    public bool HasBoth => HasSensitive && HasQuiet;

    /// <summary>True for an update that leaves out what the plugin could do before, until that is asked for.</summary>
    public bool OffersAll => IsUpdate && !ShowsAll && _all.Any(line => !line.IsNew);

    /// <summary>The types and members that were found, for who wants to check.</summary>
    public IReadOnlyList<PluginAbilityLine> Details { get; }

    public bool HasDetails => Details.Count > 0;

    /// <summary>The same in the two groups the row of an installed plugin shows them in.</summary>
    public IReadOnlyList<PluginAbilityLine> SensitiveDetails => [.. Details.Where(line => line.IsSensitive)];

    public IReadOnlyList<PluginAbilityLine> QuietDetails => [.. Details.Where(line => !line.IsSensitive)];

    public bool HasSensitiveDetails => SensitiveDetails.Count > 0;

    public bool HasQuietDetails => QuietDetails.Count > 0;

    public string DetailsText => ShowsDetails ? "Hide what Meerkat found" : "Show what Meerkat found";

    /// <summary>True if the reminder is shown that a plugin runs with the rights of the user: whenever something sensitive was found, or nothing could be.</summary>
    public bool Warns => !WasRead || _all.Any(line => line.IsSensitive);

    public string ConfirmText => IsUpdate ? "Update" : "Install";

    public string CancelText => IsUpdate ? "Not now" : "Cancel";

    /// <summary>Completes with what the user chose: true to put the plugin in place.</summary>
    public Task<bool> Answer => _answer.Task;

    private IEnumerable<PluginAbilityLine> Shown => IsUpdate && !ShowsAll ? _all.Where(line => line.IsNew) : _all;

    [RelayCommand]
    private void Confirm() => _answer.TrySetResult(true);

    [RelayCommand]
    private void Cancel() => _answer.TrySetResult(false);

    [RelayCommand]
    private void ToggleDetails()
    {
        ShowsDetails = !ShowsDetails;
        OnPropertyChanged(nameof(ShowsDetails));
        OnPropertyChanged(nameof(DetailsText));
    }

    [RelayCommand]
    private void ShowAll()
    {
        ShowsAll = true;
        foreach (var name in new[] { nameof(ShowsAll), nameof(Sensitive), nameof(Quiet), nameof(HasSensitive), nameof(HasQuiet), nameof(HasBoth), nameof(OffersAll) })
        {
            OnPropertyChanged(name);
        }
    }

    [RelayCommand]
    private void Open() => _open();
}

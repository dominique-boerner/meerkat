using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.App.Plugins;
using Meerkat.Platform.Plugins;

namespace Meerkat.App.SettingsUi;

/// <summary>
/// A line of the question: something the plugin can do. It is what Meerkat found in the code, with
/// what the author says about it, or what the author declared and Meerkat did not find.
/// </summary>
/// <param name="IsNew">True for what the version that is installed could not do.</param>
public sealed record PluginAbilityLine(string Text, string? Detail, string Chip, bool IsSensitive, bool IsNew, string Evidence)
{
    public const string NotDeclaredNote = "not declared by the author";

    public const string NotSeenNote = "declared, not seen in the code";

    public bool HasDetail => Detail is not null;

    /// <summary>What told Meerkat so, a line for the code of the plugin and one for its libraries.</summary>
    public IReadOnlyList<AbilitySource> Sources { get; init; } = [];

    /// <summary>Every type and member that was found.</summary>
    public string Full { get; init; } = string.Empty;

    /// <summary>The sentence of the author on what the plugin uses it for; null where the author wrote none.</summary>
    public string? Declared { get; init; }

    public bool HasDeclared => Declared is not null;

    /// <summary>True for what Meerkat found and the author, who declared other things, did not.</summary>
    public bool IsNotDeclared { get; init; }

    /// <summary>True for what the author declared and Meerkat did not find: a plugin may reach for it in a way Meerkat cannot see.</summary>
    public bool IsNotSeen { get; init; }

    /// <summary>
    /// True for what the author declared of a plugin whose code Meerkat could not read. Nobody looked,
    /// so the sentence stands for itself: it is neither found nor "not seen".
    /// </summary>
    public bool IsUnchecked { get; init; }

    /// <summary>True for what was found in the code, declared or not.</summary>
    public bool IsFound => !IsNotSeen && !IsUnchecked;

    /// <summary>Where the declaration and the code differ, in the words the line is marked with; null where they agree, nothing was declared or the code could not be read.</summary>
    public string? DeclarationNote => IsNotDeclared ? NotDeclaredNote : IsNotSeen ? NotSeenNote : null;

    public bool HasDeclarationNote => DeclarationNote is not null;

    /// <summary>
    /// The lines of a plugin, in the order of <see cref="PluginAbilities.All"/>: what was found, each
    /// with the sentence of the author, and between them what the author declared and was not found.
    /// The question and the row of an installed plugin are both built from this.
    /// </summary>
    /// <param name="declared">What the author declared; null for a plugin that says nothing of it, which is then shown as what was found and no more.</param>
    /// <param name="added">The ids of what the version that is installed could not do; null where there is none.</param>
    public static IReadOnlyList<PluginAbilityLine> Of(PluginFindings found, IReadOnlyList<DeclaredCapability>? declared, IReadOnlySet<string>? added = null)
    {
        var abilities = PluginAbilities.Of(found).ToDictionary(ability => ability.Ability.Id, StringComparer.Ordinal);
        var sentences = declared?.ToDictionary(capability => capability.Id, capability => capability.Text, StringComparer.Ordinal);
        var lines = new List<PluginAbilityLine>();
        foreach (var ability in PluginAbilities.All)
        {
            var sentence = sentences is not null && sentences.TryGetValue(ability.Id, out var text) ? text : null;
            if (abilities.TryGetValue(ability.Id, out var seen))
            {
                lines.Add(new PluginAbilityLine(ability.Text, ability.Detail, ability.Chip, ability.IsSensitive, added?.Contains(ability.Id) == true, seen.Evidence)
                {
                    Sources = seen.Sources,
                    Full = seen.Full,
                    Declared = sentence is { Length: > 0 } ? sentence : null,
                    IsNotDeclared = sentences is not null && sentence is null,
                });
            }
            else if (sentence is not null)
            {
                // Not found, so not new either: an update asks about what its code can do more, not about what is said of it.
                // Where the code could not be read nobody looked: the sentence is shown, and no word on whether it was seen.
                lines.Add(new PluginAbilityLine(ability.Text, ability.Detail, ability.Chip, ability.IsSensitive, false, string.Empty)
                {
                    Declared = sentence.Length > 0 ? sentence : null,
                    IsNotSeen = found.WasRead,
                    IsUnchecked = !found.WasRead,
                });
            }
        }

        return lines;
    }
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
    /// <param name="declared">What the author says the plugin can do, as the list has it; null where it says nothing. It is shown and decides nothing: whether to ask goes by what was found.</param>
    public PluginQuestionViewModel(string name, string? version, string author, string? repository, PluginFindings found, PluginFindings? installed, Action open, IReadOnlyList<DeclaredCapability>? declared = null)
    {
        _open = open;
        IsUpdate = installed is not null;
        WasRead = found.WasRead;
        Title = IsUpdate ? $"Update “{name}”{(version is null ? null : " to " + version)}?" : $"Install “{name}”?";
        Byline = IsUpdate || version is null ? author : $"{author} · {version}";
        Repository = repository;

        var added = installed is null ? null : PluginAbilities.NewIn(found, installed);
        _all = PluginAbilityLine.Of(found, declared, added);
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
        : !_all.Any(line => line.IsFound) ? "Meerkat checked its code and found nothing of what it looks for."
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
    public bool Warns => !WasRead || _all.Any(line => line.IsSensitive && line.IsFound);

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

using System.Net.Http;
using Meerkat.App.Diagnostics;
using Meerkat.App.Settings;
using Meerkat.Platform.Plugins;

namespace Meerkat.App.Plugins;

/// <summary>
/// Keeps the plugins up to date that were installed from a list, once the user switched that on.
/// Until then it does nothing: Meerkat asks no list unless a button is pressed.
/// <para>
/// A later version is fetched without a click only if it can do no more than the one that is
/// installed, by <see cref="PluginAbilities.CanDoMore"/>, which is also what decides whether
/// <i>Update</i> asks. One that can do more waits for the user. What is fetched is checked against
/// the SHA-256 of its entry and waits for the next start, as with <i>Update</i>: nothing is replaced
/// while Meerkat runs, and Meerkat does not restart for it.
/// </para>
/// <para>
/// A plugin is followed in the list it was installed from and in no other, so an entry of the same
/// Id on another list does not take its place. One that was copied into the folder by hand is
/// left alone: it may be a build somebody works on.
/// </para>
/// </summary>
/// <param name="store">Keeps what was read, so that the page of the plugins shows it; null keeps nothing.</param>
/// <param name="installed">The plugins that were found when Meerkat started, each with the version it states.</param>
/// <param name="platform">The system Meerkat runs on, as the registry names it.</param>
/// <param name="contracts">The major version of the contracts this Meerkat brings.</param>
/// <param name="tokens">The access tokens of the lists that need a sign-in; null where no list is signed in to.</param>
/// <param name="wait">Waits, in place of the clock; left out everywhere but in tests.</param>
public sealed class PluginUpdateService(
    IPluginListSource source,
    IPluginListStore? store,
    PluginInstaller installer,
    SettingsService settings,
    Func<IEnumerable<(string Id, string? Version)>> installed,
    string platform,
    int contracts,
    PluginListTokens? tokens = null,
    ErrorLog? errorLog = null,
    Func<TimeSpan, CancellationToken, Task>? wait = null)
{
    // The rhythm of the check for a new Meerkat.
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    private readonly Func<TimeSpan, CancellationToken, Task> _wait = wait ?? Task.Delay;

    // The download that was looked into and not put in place, by the Id of its plugin: it is not fetched
    // again every day. Forgotten when Meerkat ends, so it is looked into once after each start.
    private readonly Dictionary<string, string> _held = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Looks shortly after the start and then once a day, for as long as Meerkat runs.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _wait(StartupDelay, cancellationToken);
            while (true)
            {
                try
                {
                    await CheckAsync(cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Nobody waits for this task, so what ends it would end the checks without a word. It is said, and tomorrow is tried again.
                    errorLog?.Write("Looking for later versions of the plugins failed", exception);
                }

                await _wait(CheckInterval, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Meerkat ends.
        }
    }

    /// <summary>
    /// True if the version an entry offers was looked into and not put in place, because it can do
    /// more than the one that is installed. <i>Update</i> on the page of the plugins asks about it.
    /// </summary>
    public bool IsHeld(PluginDescription plugin) =>
        plugin.Download is { } download && _held.TryGetValue(plugin.Id, out var hash) && hash == download.Sha256;

    /// <summary>
    /// Reads the lists that take part and fetches what they offer for the plugins that were installed
    /// from them. A list no plugin is from is not asked. What goes wrong changes nothing and is
    /// written to the error log; it is tried again the next time.
    /// </summary>
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        // The settings and the tokens are read on the thread that called, which is the one they are changed on.
        var lists = PluginListChoice.Of(settings.Current).ReadByItself();
        if (lists.Count == 0)
        {
            return;
        }

        // A plugin that is about to go is not fetched, and one whose update waits already is not fetched twice.
        var skipped = new HashSet<string>(settings.Current.PluginsToRemove.Concat(installer.Staged()), StringComparer.OrdinalIgnoreCase);
        var candidates = installed().Where(plugin => !skipped.Contains(plugin.Id)).ToList();

        // Telling where a plugin is from reads its assembly, which is not work for the thread of the windows.
        var followed = await Task.Run(
            () => candidates
                .Select(plugin => (plugin.Id, plugin.Version, List: installer.InstalledFrom(plugin.Id)))
                .Where(plugin => plugin.List is not null && lists.Contains(plugin.List))
                .ToLookup(plugin => plugin.List!),
            cancellationToken);

        foreach (var list in lists.Where(followed.Contains))
        {
            IReadOnlyList<PluginDescription> offered;
            try
            {
                var text = await source.ReadAsync(list, tokens?.Of(list), cancellationToken);
                offered = PluginList.Parse(text);
                store?.Save(list, text);
            }
            catch (Exception exception) when (exception is HttpRequestException or FormatException
                || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                errorLog?.Write($"The list of plugins of {list.Host} could not be read to keep the plugins up to date", exception);
                continue;
            }

            foreach (var plugin in followed[list])
            {
                var entry = offered.FirstOrDefault(listed => string.Equals(listed.Id, plugin.Id, StringComparison.OrdinalIgnoreCase));
                if (entry is not { Download: { } download }
                    || !entry.Platforms.Contains(platform, StringComparer.Ordinal)
                    || entry.Contracts != contracts
                    || !entry.IsLaterThan(plugin.Version)
                    || IsHeld(entry))
                {
                    continue;
                }

                try
                {
                    var fetched = await installer.FetchAsync(entry, list, cancellationToken);
                    if (!await Task.Run(() => StageUnlessItCanDoMore(fetched), cancellationToken))
                    {
                        _held[entry.Id] = download.Sha256;
                    }
                }
                catch (PluginInstallException exception)
                {
                    errorLog?.Write($"Plugin '{entry.Id}' could not be updated", exception);
                }
            }
        }
    }

    // Reads the code that is installed and unpacks the download: work on files, done off the thread of the windows.
    private bool StageUnlessItCanDoMore(FetchedPlugin fetched)
    {
        if (installer.InstalledFindings(fetched.Plugin.Id) is not { } before || PluginAbilities.CanDoMore(fetched.Found, before))
        {
            return false;
        }

        installer.Stage(fetched);
        return true;
    }
}

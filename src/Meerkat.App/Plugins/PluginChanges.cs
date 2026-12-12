using System.IO;
using Meerkat.App.Diagnostics;
using Meerkat.App.Settings;

namespace Meerkat.App.Plugins;

/// <summary>
/// What the user asked to change about the plugins while they were in use. A loaded plugin keeps its
/// files open, so its folder can neither go nor be replaced while Meerkat runs: the change is noted
/// and made here, when Meerkat starts and before anything of a plugin is loaded.
/// </summary>
public static class PluginChanges
{
    /// <summary>
    /// Removes the plugins that wait to be removed and forgets what was noted about them, then moves
    /// in the plugins that were fetched. What could not be done stays as it is, for the next start.
    /// A plugin that is removed does not come back with a version of it that was fetched: an update
    /// may have been fetched without a click, and the user asked for the plugin to go.
    /// </summary>
    /// <param name="userPluginDirectory">Where the user installs plugins; nothing outside it is touched.</param>
    /// <param name="stagingDirectory">Where fetched plugins wait, a folder for each; null if nothing is fetched.</param>
    public static void Apply(SettingsService settings, string userPluginDirectory, ErrorLog? errorLog = null, string? stagingDirectory = null)
    {
        var removed = new HashSet<string>(settings.Current.PluginsToRemove.Where(IsPluginName), StringComparer.OrdinalIgnoreCase);
        Remove(settings, userPluginDirectory, errorLog);
        if (stagingDirectory is not null)
        {
            MoveIn(userPluginDirectory, stagingDirectory, removed, errorLog);
        }
    }

    /// <summary>
    /// Whether a name is that of a folder directly in the plugins folder. The settings can be edited
    /// by hand, so a name from them is not taken for one before it was looked at.
    /// </summary>
    public static bool IsPluginName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not ("." or "..")
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, (char)92, ':']) < 0;

    private static void Remove(SettingsService settings, string userPluginDirectory, ErrorLog? errorLog)
    {
        var current = settings.Current;
        if (current.PluginsToRemove.Count == 0)
        {
            return;
        }

        var left = new List<string>();
        foreach (var name in current.PluginsToRemove.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!IsPluginName(name))
            {
                continue;
            }

            try
            {
                // By its name whatever its case, as the settings may be written by hand and Linux tells the two apart.
                var directory = Directory.Exists(userPluginDirectory)
                    ? Directory.EnumerateDirectories(userPluginDirectory).FirstOrDefault(found => string.Equals(Path.GetFileName(found), name, StringComparison.OrdinalIgnoreCase))
                    : null;
                if (directory is not null)
                {
                    Directory.Delete(directory, recursive: true);
                }

                current.DisabledPlugins.RemoveAll(disabled => string.Equals(disabled, name, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                left.Add(name);
                errorLog?.Write($"Plugin '{name}' could not be removed", exception);
            }
        }

        current.PluginsToRemove = left;
        try
        {
            settings.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            errorLog?.Write("What was removed of the plugins could not be noted", exception);
        }
    }

    private static void MoveIn(string userPluginDirectory, string stagingDirectory, HashSet<string> removed, ErrorLog? errorLog)
    {
        if (!Directory.Exists(stagingDirectory))
        {
            return;
        }

        foreach (var staged in Directory.EnumerateDirectories(stagingDirectory).ToList())
        {
            var name = Path.GetFileName(staged);
            try
            {
                // Only a folder that was finished holds the assembly of its name; anything else is what an
                // installation left behind that did not get that far. What was fetched of a plugin that
                // was removed just now goes as well.
                if (!IsPluginName(name) || name.StartsWith('.') || !File.Exists(Path.Combine(staged, name + ".dll")) || removed.Contains(name))
                {
                    Directory.Delete(staged, recursive: true);
                    continue;
                }

                var target = Path.Combine(userPluginDirectory, name);
                Directory.CreateDirectory(userPluginDirectory);
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, recursive: true);
                }

                Directory.Move(staged, target);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                errorLog?.Write($"Plugin '{name}' could not be installed", exception);
            }
        }
    }
}

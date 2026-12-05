using System.IO;
using Meerkat.App.Diagnostics;
using Meerkat.App.Settings;

namespace Meerkat.App.Plugins;

/// <summary>
/// What the user asked to change about the plugins while they were in use. A loaded plugin keeps its
<<<<<<< HEAD
/// files open, so its folder can neither go nor be replaced while Meerkat runs: the change is noted
/// and made here, when Meerkat starts and before anything of a plugin is loaded.
=======
/// files open, so its folder cannot go while Meerkat runs: the change is noted in the settings and
/// made here, when Meerkat starts and before anything of a plugin is loaded.
>>>>>>> origin/main
/// </summary>
public static class PluginChanges
{
    /// <summary>
<<<<<<< HEAD
    /// Removes the plugins that wait to be removed and forgets what was noted about them, then moves
    /// in the plugins that were fetched. What could not be done stays as it is, for the next start.
    /// </summary>
    /// <param name="userPluginDirectory">Where the user installs plugins; nothing outside it is touched.</param>
    /// <param name="stagingDirectory">Where fetched plugins wait, a folder for each; null if nothing is fetched.</param>
    public static void Apply(SettingsService settings, string userPluginDirectory, ErrorLog? errorLog = null, string? stagingDirectory = null)
    {
        Remove(settings, userPluginDirectory, errorLog);
        if (stagingDirectory is not null)
        {
            MoveIn(userPluginDirectory, stagingDirectory, errorLog);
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
=======
    /// Removes the plugins that wait to be removed, and forgets what was noted about them. What could
    /// not be removed stays noted, for the next start.
    /// </summary>
    /// <param name="userPluginDirectory">Where the user installs plugins; nothing outside it is touched.</param>
    public static void Apply(SettingsService settings, string userPluginDirectory, ErrorLog? errorLog = null)
>>>>>>> origin/main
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

<<<<<<< HEAD
    private static void MoveIn(string userPluginDirectory, string stagingDirectory, ErrorLog? errorLog)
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
                // installation left behind that did not get that far.
                if (!IsPluginName(name) || name.StartsWith('.') || !File.Exists(Path.Combine(staged, name + ".dll")))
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
=======
    /// <summary>
    /// Whether a name is that of a folder directly in the plugins folder. The settings can be edited
    /// by hand, so a name from them is not taken for one before it was looked at.
    /// </summary>
    public static bool IsPluginName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not ("." or "..")
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, (char)92, ':']) < 0;
>>>>>>> origin/main
}

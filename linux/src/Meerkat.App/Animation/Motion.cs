using System.Globalization;

namespace Meerkat.App.Animation;

/// <summary>Whether the user wants things to move.</summary>
internal static class Motion
{
    /// <summary>False when animations are switched off in the settings of KDE.</summary>
    public static bool IsEnabled => !IsSwitchedOff(KdeGlobals);

    private static string KdeGlobals => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "kdeglobals");

    internal static bool IsSwitchedOff(string kdeGlobals)
    {
        try
        {
            // KDE keeps the speed of all animations as a factor of their length; none at all is "instant".
            return File.Exists(kdeGlobals) && File.ReadLines(kdeGlobals)
                .Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
                .Any(parts => parts is ["AnimationDurationFactor", var value]
                    && double.TryParse(value, CultureInfo.InvariantCulture, out var factor)
                    && factor == 0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

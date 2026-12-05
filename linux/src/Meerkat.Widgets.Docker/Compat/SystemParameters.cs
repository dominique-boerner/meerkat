// The one question the shared code asks WPF about the computer, answered from sysfs.
namespace System.Windows;

internal enum PowerLineStatus
{
    Offline,
    Online,
    Unknown,
}

internal static class SystemParameters
{
    private const string PowerSupplies = "/sys/class/power_supply";

    public static PowerLineStatus PowerLineStatus => Read(PowerSupplies);

    internal static PowerLineStatus Read(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return PowerLineStatus.Unknown;
        }

        var mains = Directory.EnumerateDirectories(directory)
            .Where(supply => ReadValue(supply, "type") == "Mains")
            .Select(supply => ReadValue(supply, "online"))
            .ToList();
        return mains.Count == 0 ? PowerLineStatus.Unknown
            : mains.Contains("1") ? PowerLineStatus.Online
            : PowerLineStatus.Offline;
    }

    private static string? ReadValue(string supply, string name)
    {
        try
        {
            return File.ReadAllText(Path.Combine(supply, name)).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

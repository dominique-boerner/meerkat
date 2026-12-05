using Meerkat.Abstractions;

namespace Meerkat.Platform.Linux;

/// <summary>
/// What the kernel tells about the power supplies, as files: one folder for each battery and each
/// adapter, with a file "type" and, for a battery, a file "status".
/// </summary>
/// <param name="suppliesDirectory">Where the kernel lists the power supplies.</param>
public sealed class LinuxPowerStatus(string suppliesDirectory = "/sys/class/power_supply") : IPowerStatus
{
    // A battery that is being used up. One that is full or charging has power from elsewhere, and the
    // battery of a mouse or a headset is not the one the computer runs on: its scope is "Device".
    public bool IsOnBattery
    {
        get
        {
            try
            {
                return Directory.Exists(suppliesDirectory)
                    && Directory.EnumerateDirectories(suppliesDirectory).Any(supply =>
                        Read(supply, "type") == "Battery"
                        && Read(supply, "scope") != "Device"
                        && Read(supply, "status") == "Discharging");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Not telling counts as not on battery, as the contract has it.
                return false;
            }
        }
    }

    private static string? Read(string supply, string name)
    {
        var file = Path.Combine(supply, name);
        return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }
}

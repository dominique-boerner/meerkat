using Meerkat.Abstractions;
using Meerkat.Platform.MacOS.Native;
using System.Runtime.InteropServices;

namespace Meerkat.Platform.MacOS;

/// <summary>What IOKit tells about the power source the Mac draws from right now.</summary>
public sealed class MacPowerStatus : IPowerStatus
{
    private const string Library = "/System/Library/Frameworks/IOKit.framework/IOKit";

    public bool IsOnBattery
    {
        get
        {
            var info = IOPSCopyPowerSourcesInfo();
            if (info == 0)
            {
                // Not telling counts as not on battery, as the contract has it.
                return false;
            }

            try
            {
                // A constant of IOKit, not to be released: "Battery Power", "AC Power" or "UPS Power".
                return CoreFoundation.ReadString(IOPSGetProvidingPowerSourceType(info)) == "Battery Power";
            }
            finally
            {
                CoreFoundation.Release(info);
            }
        }
    }

    [DllImport(Library)]
    private static extern nint IOPSCopyPowerSourcesInfo();

    [DllImport(Library)]
    private static extern nint IOPSGetProvidingPowerSourceType(nint snapshot);
}

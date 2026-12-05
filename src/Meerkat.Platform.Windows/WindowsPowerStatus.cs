using System.Runtime.InteropServices;
using Meerkat.Abstractions;

namespace Meerkat.Platform.Windows;

public sealed class WindowsPowerStatus : IPowerStatus
{
    // What Windows names the state in which the computer is not plugged in; 1 is plugged in, 255 unknown.
    private const byte Offline = 0;

    public bool IsOnBattery => GetSystemPowerStatus(out var status) && status.AcLineStatus == Offline;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }
}

using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows;

/// <summary>The setting "Animation effects" of Windows, under Accessibility, Visual effects.</summary>
internal sealed class WindowsSystemAnimations : ISystemAnimations
{
    private const uint GetClientAreaAnimation = 0x1042;

    public bool AreEnabled => !SystemParametersInfo(GetClientAreaAnimation, 0, out var enabled, 0) || enabled;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, [MarshalAs(UnmanagedType.Bool)] out bool value, uint update);
}

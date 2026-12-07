using Meerkat.Platform.MacOS.Native;

namespace Meerkat.Platform.MacOS;

/// <summary>Follows "Reduce motion" in System Settings → Accessibility → Display.</summary>
public sealed class MacSystemAnimations : ISystemAnimations
{
    public bool AreEnabled =>
        !ObjC.GetBool(ObjC.Get(ObjC.Class("NSWorkspace"), "sharedWorkspace"), "accessibilityDisplayShouldReduceMotion");
}

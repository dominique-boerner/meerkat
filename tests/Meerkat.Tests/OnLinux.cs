namespace Meerkat.Tests;

/// <summary>
/// A test of what only Linux does, such as a file system that tells "Ideas" from "ideas". Elsewhere it is
/// shown as skipped, so that nobody takes it for passed.
/// </summary>
public sealed class OnLinuxFactAttribute : FactAttribute
{
    public OnLinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Only Linux does this.";
        }
    }
}

/// <inheritdoc cref="OnLinuxFactAttribute"/>
public sealed class OnLinuxTheoryAttribute : TheoryAttribute
{
    public OnLinuxTheoryAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Only Linux does this.";
        }
    }
}

/// <summary>A test of what a shell of Linux and of macOS does alike; skipped on Windows.</summary>
public sealed class OnLinuxOrMacOSFactAttribute : FactAttribute
{
    public OnLinuxOrMacOSFactAttribute()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            Skip = "Only Linux and macOS have this shell.";
        }
    }
}

/// <summary>A test of what only Windows does, such as where it looks for a program; skipped elsewhere.</summary>
public sealed class OnWindowsFactAttribute : FactAttribute
{
    public OnWindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Only Windows does this.";
        }
    }
}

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

namespace Meerkat.Platform.MacOS.Tests;

/// <summary>A test that asks macOS itself. Elsewhere it is shown as skipped, so that nobody takes it for passed.</summary>
public sealed class OnMacOSFactAttribute : FactAttribute
{
    public OnMacOSFactAttribute()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip = "Only macOS does this.";
        }
    }
}

/// <summary>A folder of its own for a test.</summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mk-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

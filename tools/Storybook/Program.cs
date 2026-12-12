using Avalonia;
using Avalonia.Browser;

namespace Meerkat.Storybook;

internal static class Program
{
    /// <summary>What the address of the page asked for: the story to begin with, and the look.</summary>
    public static string? Story { get; private set; }

    public static string? Look { get; private set; }

    private static Task Main(string[] args)
    {
        Story = args.ElementAtOrDefault(0);
        Look = args.ElementAtOrDefault(1);
        return AppBuilder.Configure<App>().WithInterFont().StartBrowserAppAsync("out");
    }
}

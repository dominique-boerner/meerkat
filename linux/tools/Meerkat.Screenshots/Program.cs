using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Meerkat.Screenshots;

public static class Program
{
    private const string Usage = """
        usage: dotnet run --project linux/tools/Meerkat.Screenshots -- [name ...] [--list] [--out <directory>] [--scale <factor>]
          name     renders the shots whose name contains one of the given texts; without any, all of them
          --out    where the PNG files go (default: linux/artifacts/screenshots)
          --scale  pixels per unit (default: 2; 1 is what an unscaled screen shows)
        """;

    // Found by HeadlessUnitTestSession through reflection.
    // Skia draws as it would on a screen; UseHeadless brings the text shaper along.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<ScreenshotApp>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public static int Main(string[] args)
    {
        var filters = new List<string>();
        string? output = null;
        var scale = 2.0;
        var list = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--list":
                    list = true;
                    break;
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--scale" when index + 1 < args.Length
                    && double.TryParse(args[index + 1], CultureInfo.InvariantCulture, out var factor) && factor > 0:
                    scale = factor;
                    index++;
                    break;
                case var other when other.StartsWith('-'):
                    Console.WriteLine(Usage);
                    return other is "-h" or "--help" ? 0 : 2;
                default:
                    filters.Add(args[index]);
                    break;
            }
        }

        var shots = Discover()
            .Where(shot => filters.Count == 0 || filters.Any(filter => shot.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (list)
        {
            shots.ForEach(shot => Console.WriteLine(shot.Name));
            return 0;
        }

        if (shots.Count == 0)
        {
            Console.WriteLine("No shot matches.");
            return 2;
        }

        output = Path.GetFullPath(output ?? DefaultOutput());
        Directory.CreateDirectory(output);

        // The same numbers and dates on every computer.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var log = new LogCollector();
        Logger.Sink = log;

        var failed = 0;
        using var session = HeadlessUnitTestSession.StartNew(typeof(Program));
        foreach (var shot in shots)
        {
            var path = Path.Combine(output, shot.Name + ".png");
            Console.WriteLine(path);
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                // Every dispatch runs in an application of its own, so no shot sees what another left behind.
                // Waiting without await keeps this loop on the main thread: continuing on the thread of the session
                // would make its disposal at the end wait for itself.
                session.Dispatch(() => RenderAsync(shot, path, scale), timeout.Token).GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                failed++;
                Console.WriteLine($"    FAILED: {exception}");
            }
        }

        Console.WriteLine($"{shots.Count - failed} of {shots.Count} rendered, {log.Count} warnings from Avalonia.");
        return failed == 0 ? 0 : 1;
    }

    private static async Task<bool> RenderAsync(Shot shot, string path, double scale)
    {
        var view = shot.Create();
        var window = view as Window ?? new Window
        {
            Content = new Border { Margin = new Thickness(shot.Margin), Child = view },
        };
        if (view is not Window)
        {
            window.Background = window.TryFindResource("Overlay.SurfaceSolid", out var brush) ? brush as IBrush : null;
        }

        window.Width = shot.Width;
        if (shot.Height is { } height)
        {
            window.Height = height;
        }
        else
        {
            window.SizeToContent = SizeToContent.Height;
        }

        window.Show();
        window.SetRenderScaling(scale);
        Dispatcher.UIThread.RunJobs();
        if (shot.Prepare is { } prepare)
        {
            await prepare(window);
            Dispatcher.UIThread.RunJobs();
        }

        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was rendered.");
        frame.Save(path, new PngBitmapEncoderOptions());
        window.Close();
        return true;
    }

    private static IEnumerable<Shot> Discover()
    {
        var shots = Assembly.GetExecutingAssembly().GetTypes()
            .Where(type => type is { IsAbstract: false, IsInterface: false } && type.IsAssignableTo(typeof(IShots)))
            .SelectMany(type => ((IShots)Activator.CreateInstance(type, nonPublic: true)!).Shots())
            .OrderBy(shot => shot.Name, StringComparer.Ordinal)
            .ToList();
        var twice = shots.GroupBy(shot => shot.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        return twice is null ? shots : throw new InvalidOperationException($"Two shots are called '{twice.Key}'.");
    }

    private static string DefaultOutput()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Meerkat.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? Environment.CurrentDirectory, "linux", "artifacts", "screenshots");
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

// One headless application at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Meerkat.Linux.Views.Docker.Tests;

/// <summary>The application the tests run in: the theme of the overlay and nothing else.</summary>
public sealed class TestApp : Application
{
    // Found by HeadlessUnitTestSession through reflection.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        var theme = new Uri("avares://Meerkat.Abstractions/Themes/OverlayTheme.axaml");
        Styles.Add(new StyleInclude(theme) { Source = theme });
    }
}

internal static class Headless
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    /// <summary>Runs a test on the UI thread of an application of its own.</summary>
    public static Task RunAsync(Action test) => Session.Dispatch(test, CancellationToken.None);

    /// <summary>Puts a view into a window and shows it.</summary>
    public static Window Show(Control view, double width = 600, double height = 640)
    {
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        Settle(window);
        return window;
    }

    /// <summary>Lets bindings and layout catch up; scrolling to the end takes more than one pass.</summary>
    public static void Settle(Window window)
    {
        for (var pass = 0; pass < 5; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    public static void Click(Window window, Control control)
    {
        var middle = Middle(window, control);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Settle(window);
    }

    public static Point Middle(Window window, Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
        ?? throw new InvalidOperationException("The control is not in the window.");

    public static IEnumerable<T> Shown<T>(Visual root)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().Where(control => control.IsEffectivelyVisible);

    /// <summary>The button the user sees with this tooltip.</summary>
    public static Button WithTip(Visual root, string tip) =>
        Shown<Button>(root).First(button => ToolTip.GetTip(button) as string == tip);
}

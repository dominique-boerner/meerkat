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

namespace Meerkat.App.Linux.Tests;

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

    public static Task RunAsync(Func<Task> test) => Session.Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        CancellationToken.None);

    /// <summary>Lets posted work, bindings and layout catch up.</summary>
    public static void Settle(Window? window = null)
    {
        for (var pass = 0; pass < 5; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window?.UpdateLayout();
        }
    }

    public static void Press(Window window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Settle(window);
    }

    public static void Click(Window window, Control control, MouseButton button = MouseButton.Left)
    {
        var middle = control.TranslatePoint(new Avalonia.Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("The control is not in the window.");
        window.MouseMove(middle);
        window.MouseDown(middle, button);
        window.MouseUp(middle, button);
        Settle(window);
    }

    public static IEnumerable<T> Shown<T>(Visual root)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().Where(control => control.IsEffectivelyVisible);

    public static IEnumerable<string> Texts(Visual root) =>
        Shown<TextBlock>(root).Select(block => block.Text ?? string.Empty);
}

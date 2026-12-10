using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Overlay;
using Meerkat.Platform;

namespace Meerkat.Views.Tests;

/// <summary>
/// The pictures of the documentation: the windows of Meerkat as they are, with sample data, in the
/// dark and in the light look. Set MEERKAT_DOCS_PICTURES to a folder, usually docs/images, and the
/// tests write them there; without it they only prove that every scene can still be shown.
/// </summary>
public class DocsPicturesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 14, 32, 0, TimeSpan.Zero);
    private static readonly ScreenInfo Monitor = new("Test", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1, IsPrimary: true);

    public static TheoryData<string> Looks => ["dark", "light"];

    [Theory]
    [MemberData(nameof(Looks))]
    public Task StatusBar_NamesWhatBroke(string look) => Headless.Run(() =>
    {
        var viewModel = new StatusBarViewModel();
        viewModel.Update(
            [
                Snapshot("Docker", "7/8", WidgetSeverity.Ok, ""),
                Snapshot("Server", "3/3", WidgetSeverity.Ok, ""),
                Snapshot("Services", "5/5", WidgetSeverity.Ok, ""),
                Snapshot("Git", "4/5", WidgetSeverity.Error, "", new WidgetAlert(WidgetSeverity.Error, "Pipeline failed", "shop-core · main · test", Now.AddMinutes(-4))
                {
                    Action = new WidgetAlertAction("Retry", "retry"),
                }),
            ],
            Now,
            "Ctrl+Alt+M",
            null);
        var window = new StatusBarWindow(new NoOverlayWindows()) { DataContext = viewModel };
        window.SetWorkingArea(Monitor.WorkingArea);
        window.Reveal();

        Picture(window, "status-bar", look);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public Task ActionSearch_AsksWhichContainer(string look) => Headless.Run(() =>
    {
        var restart = new WidgetAction
        {
            Id = "restart",
            Title = "Restart container",
            TargetPrompt = "Choose a container",
            Targets = () =>
            [
                new WidgetActionTargetGroup("This computer", [new("shop-redis", "shop-redis", "running", WidgetSeverity.Ok), new("shop-api", "shop-api", "running", WidgetSeverity.Ok)]),
                new WidgetActionTargetGroup("web-1", [new("shop-postgres", "shop-postgres", "exited · 137", WidgetSeverity.Error)]),
                new WidgetActionTargetGroup("backup-1", [new("proxy", "proxy", "running", WidgetSeverity.Ok, "This machine is read-only")]),
            ],
            Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
        };
        var window = new ActionPaletteWindow(
            new ActionPaletteViewModel(
                [
                    new PaletteAction("docker", "Docker", "", restart),
                    new PaletteAction("docker", "Docker", "", Simple("logs", "Show container logs")),
                    new PaletteAction("git", "Git", "", Simple("retry", "Run failed pipeline again")),
                    new PaletteAction("server", "Server", "", Simple("terminal", "Open terminal")),
                ],
                []),
            new NoOverlayWindows());
        window.Open(Monitor);
        Headless.Settle(window);
        window.Type("rest");
        window.Press(Key.Enter);

        Picture(window, "action-search", look);
        window.Close();
    });

    private static WidgetAction Simple(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
    };

    private static WidgetSnapshot Snapshot(string label, string summary, WidgetSeverity severity, string icon, params WidgetAlert[] alerts) =>
        new(new WidgetStatus(label, summary, severity), alerts, WidgetId: label.ToLowerInvariant(), Icon: icon);

    // Twice the size of the window, so that the picture is sharp where it is shown smaller.
    private static void Picture(Window window, string name, string look)
    {
        window.RequestedThemeVariant = look == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
        Headless.Settle(window);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);

        if (Environment.GetEnvironmentVariable("MEERKAT_DOCS_PICTURES") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            using var file = File.Create(Path.Combine(folder, $"{name}-{look}.png"));
            frame.Save(file, new PngBitmapEncoderOptions());
        }
    }
}

using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.App.Overlay;
using Meerkat.Platform;

namespace Meerkat.Views.Tests;

public class PanelWindowTests
{
    private static readonly PixelRect Bounds = new(1240, 0, 680, 1040);

    [Fact]
    public Task Panel_ShowsATabForEveryWidget_AndThePageOfTheSelectedOne() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"), Entry("Git", "pull requests"));

        var texts = VisibleTexts(window);
        Assert.Contains("Docker", texts);
        Assert.Contains("Git", texts);
        Assert.Contains("containers", texts);
        Assert.Contains("header of Docker", texts);
        Assert.DoesNotContain("pull requests", texts);

        viewModel.SelectCommand.Execute(viewModel.Widgets[1]);
        Headless.Settle();

        texts = VisibleTexts(window);
        Assert.Contains("pull requests", texts);
        Assert.DoesNotContain("containers", texts);
        window.Close();
    });

    [Fact]
    public Task Panel_SaysHowManyWidgetsNeedAttention() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"));

        viewModel.SetAttentionCount(2);
        Headless.Settle();

        Assert.Contains("2 need attention", VisibleTexts(window));
        window.Close();
    });

    [Fact]
    public Task Tab_ShowsABadge_OnlyWhileItsWidgetWarnsOrFails() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"), Entry("Git", "pull requests"));

        Assert.DoesNotContain(window.All<Ellipse>(), badge => badge.IsEffectivelyVisible);

        viewModel.Widgets[1].Badge = WidgetSeverity.Error;
        Headless.Settle();

        Assert.Single(window.All<Ellipse>(), badge => badge.IsEffectivelyVisible);
        window.Close();
    });

    [Fact]
    public Task SuspendedWidget_ShowsWhatHappened_AndOffersToRestartIt() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"));
        Assert.DoesNotContain("Widget was suspended", VisibleTexts(window));

        var restarted = false;
        viewModel.Widgets[0].Failure = new WidgetFailureViewModel("InvalidOperationException: boom", new RelayCommand(() => restarted = true), new RelayCommand(() => { }));
        Headless.Settle();

        var texts = VisibleTexts(window);
        Assert.Contains("Widget was suspended", texts);
        Assert.Contains("InvalidOperationException: boom", texts);

        var restart = window.All<Button>().Single(button => button.Content as string == "Restart widget");
        restart.Command!.Execute(null);
        Assert.True(restarted);
        window.Close();
    });

    [Fact]
    public Task Panel_TakesExactlyThePixelsItIsGiven_AndIsAPanelToTheSystem() => Headless.Run(() =>
    {
        var (window, _, system) = Open(Entry("Docker", "containers"));

        Assert.Equal(Bounds.Position, window.Position);
        Assert.Equal(Bounds.Width, (int)window.Bounds.Width);
        Assert.Equal(Bounds.Height, (int)window.Bounds.Height);
        Assert.True(window.IsVisible);
        Assert.Contains(OverlayWindowKind.Panel, system.Configured);
        Assert.DoesNotContain(OverlayWindowKind.StatusBar, system.Configured);
        window.Close();
    });

    [Fact]
    public Task Escape_AsksToCloseThePanel_AndDismissHidesIt() => Headless.Run(() =>
    {
        var (window, _, _) = Open(Entry("Docker", "containers"));
        var dismissed = 0;
        window.Dismissed += (_, _) => dismissed++;

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Headless.Settle();
        Assert.Equal(1, dismissed);

        window.Dismiss(animated: false);
        Assert.False(window.IsVisible);
        window.Close();
    });

    [Fact]
    public Task HeaderButtons_AskForTheSettingsAndToClose() => Headless.Run(() =>
    {
        var (window, viewModel, _) = Open(Entry("Docker", "containers"));
        var asked = new List<string>();
        viewModel.SettingsRequested += (_, _) => asked.Add("settings");
        viewModel.CloseRequested += (_, _) => asked.Add("close");

        foreach (var tip in new[] { "Settings", "Close panel" })
        {
            window.All<Button>().Single(button => ToolTip.GetTip(button) as string == tip).Command!.Execute(null);
        }

        Assert.Equal(["settings", "close"], asked);
        window.Close();
    });

    [Fact]
    public Task Panel_IsThereAtOnce_AndGoneAtOnce_WhenAnimationsAreTurnedOff() => Headless.Run(() =>
    {
        var animations = new FakeSystemAnimations();
        var viewModel = new PanelViewModel();
        viewModel.AddWidget(Entry("Notes", "page of the notes"));
        var window = new PanelWindow(new NoOverlayWindows(), animations) { DataContext = viewModel };
        var root = window.FindControl<Control>("PanelRoot")!;
        var slide = (TranslateTransform)root.RenderTransform!;
        window.MoveToBounds(Bounds);

        // With animations it starts out of sight and arrives over time.
        window.Open();
        Assert.Equal(0, root.Opacity);
        Assert.NotEqual(0, slide.X);
        window.Dismiss(animated: true);
        Assert.True(window.IsVisible);
        window.Dismiss(animated: false);

        // The setting is asked each time, so it takes effect without a restart.
        animations.AreEnabled = false;
        window.Open();
        Assert.Equal(1, root.Opacity);
        Assert.Equal(0, slide.X);

        window.Dismiss(animated: true);
        Assert.False(window.IsVisible);
        window.Close();
    });

    private static (PanelWindow Window, PanelViewModel ViewModel, NoOverlayWindows System) Open(params WidgetEntryViewModel[] entries)
    {
        var viewModel = new PanelViewModel();
        foreach (var entry in entries)
        {
            viewModel.AddWidget(entry);
        }

        var system = new NoOverlayWindows();
        var window = new PanelWindow(system, new FakeSystemAnimations()) { DataContext = viewModel };
        window.MoveToBounds(Bounds);
        window.Open();
        Headless.Settle();
        return (window, viewModel, system);
    }

    private static WidgetEntryViewModel Entry(string title, string page) => new(title.ToLowerInvariant(), title, "\uE7BA")
    {
        Content = new TextBlock { Text = page },
        HeaderContent = new TextBlock { Text = $"header of {title}" },
    };

    private static List<string?> VisibleTexts(PanelWindow window) =>
        window.All<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
}

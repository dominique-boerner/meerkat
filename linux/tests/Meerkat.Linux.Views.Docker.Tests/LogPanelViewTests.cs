using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.ViewModels;
using Meerkat.Widgets.Docker.Views;

namespace Meerkat.Linux.Views.Docker.Tests;

/// <summary>The log follows new lines while its end is in view, and stays put while the user reads further up.</summary>
public sealed class LogPanelViewTests
{
    [Fact]
    public Task NewLines_AreFollowed() => Headless.RunAsync(() =>
    {
        var log = new Log();
        log.Append(300);
        Assert.True(log.IsAtEnd);
        Assert.True(log.Panel.IsFollowing);

        // Another batch, as the pump hands them over.
        log.Append(500);
        Assert.True(log.IsAtEnd);
        Assert.True(log.Panel.IsFollowing);
    });

    [Fact]
    public Task ScrollingUp_StopsFollowing_AndScrollingBackToTheEnd_ResumesIt() => Headless.RunAsync(() =>
    {
        var log = new Log();
        log.Append(300);

        log.Wheel(3);
        Assert.False(log.Panel.IsFollowing);
        var offset = log.Scroll.Offset.Y;
        log.Append(40);
        Assert.Equal(offset, log.Scroll.Offset.Y);
        Assert.False(log.Panel.IsFollowing);

        for (var step = 0; step < 100 && !log.Panel.IsFollowing; step++)
        {
            log.Wheel(-3);
        }

        Assert.True(log.Panel.IsFollowing);
        log.Append(40);
        Assert.True(log.IsAtEnd);
    });

    [Fact]
    public Task LinesOfOddShape_DoNotPullTheUserBackToTheEnd() => Headless.RunAsync(() =>
    {
        var log = new Log();

        // A carriage return of a progress bar and characters of another font must not make a row taller:
        // the list estimates its length from its rows, and a changing length would count as new lines.
        log.Append(400, index => (index % 7) switch
        {
            0 => $"{index} 10 %\r50 %\r100 %",
            1 => $"{index} done ✅ 完成 🚀",
            _ => $"line {index}",
        });
        Assert.True(log.IsAtEnd);

        for (var step = 0; step < 20; step++)
        {
            var before = log.Scroll.Offset.Y;
            log.Wheel(2);
            Assert.False(log.Panel.IsFollowing);
            Assert.True(log.Scroll.Offset.Y < before);
        }

        Assert.Single(Headless.Shown<Grid>(log.View).Where(grid => grid.Classes.Contains("line")).Select(grid => grid.Bounds.Height).Distinct());
    });

    [Fact]
    public Task AFullBuffer_KeepsTheNewestLineInView() => Headless.RunAsync(() =>
    {
        var log = new Log(maxLines: 200);
        log.Append(200);

        // From here on one line leaves for every line that comes; the length stays what it is.
        log.Append(50);
        Assert.Equal(200, log.Panel.Lines.Count);
        Assert.True(log.IsAtEnd);
        Assert.True(log.Panel.IsFollowing);
        Assert.Contains(Headless.Shown<TextBlock>(log.View), text => text.Text == "line 249");
    });

    [Fact]
    public Task AFilter_AndItsRemoval_LeaveTheEndInView() => Headless.RunAsync(() =>
    {
        var log = new Log();
        log.Append(400);

        log.Panel.FilterText = "line 3";
        Headless.Settle(log.Window);
        Assert.True(log.IsAtEnd);

        log.Panel.FilterText = string.Empty;
        Headless.Settle(log.Window);
        Assert.True(log.IsAtEnd);
        Assert.True(log.Panel.IsFollowing);
    });

    [Fact]
    public Task TheFooter_SaysWhetherTheLogIsFollowed() => Headless.RunAsync(() =>
    {
        var log = new Log();
        var footer = log.View.FindControl<TextBlock>("Following")!;
        log.Append(300);
        Assert.Equal("Following", footer.Text);

        log.Wheel(3);
        Assert.Equal("Not following – scroll to the end", footer.Text);

        // Paused says more than that.
        log.Panel.IsPaused = true;
        Headless.Settle(log.Window);
        Assert.Equal("Paused", footer.Text);
    });

    private sealed class Log
    {
        private int _count;

        public Log(int maxLines = 5000)
        {
            Panel = new LogPanelViewModel(new FakeContainerProvider(), "c1", "web", maxLines, "docker logs -f web", () => { });
            View = new LogPanelView { DataContext = Panel };
            Window = Headless.Show(View, 600, 300);
        }

        public LogPanelViewModel Panel { get; }

        public LogPanelView View { get; }

        public Window Window { get; }

        public ScrollViewer Scroll => View.FindControl<ListBox>("LogList")!.GetVisualDescendants().OfType<ScrollViewer>().Single();

        public bool IsAtEnd => Scroll.Extent.Height > Scroll.Viewport.Height
            && Scroll.Offset.Y >= Scroll.Extent.Height - Scroll.Viewport.Height - 1;

        public void Append(int lines, Func<int, string>? text = null)
        {
            Panel.Append([.. Enumerable.Range(_count, lines).Select(index =>
                new LogLine(DateTimeOffset.UnixEpoch.AddSeconds(index), text?.Invoke(index) ?? $"line {index}", index % 10 == 9))]);
            _count += lines;
            Headless.Settle(Window);
        }

        /// <summary>Turns the wheel over the list; up is positive.</summary>
        public void Wheel(double notches)
        {
            Window.MouseWheel(new Point(300, 100), new Vector(0, notches), RawInputModifiers.None);
            Headless.Settle(Window);
        }
    }
}

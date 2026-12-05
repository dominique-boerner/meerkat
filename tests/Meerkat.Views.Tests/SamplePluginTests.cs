using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Plugins.Sample;

namespace Meerkat.Views.Tests;

public class SamplePluginTests
{
    [Fact]
    public Task Page_ShowsWhatTheWidgetRead_WithTheTheme() => Headless.Run(() =>
    {
        var widget = new DiskWidget(new Visible());
        widget.StartAsync(CancellationToken.None).GetAwaiter().GetResult();

        var window = Headless.Show(widget.View);

        var texts = window.All<TextBlock>().Select(text => text.Text).ToList();
        Assert.Contains(texts, text => text is not null && text.EndsWith("GB free", StringComparison.Ordinal));
        Assert.Contains(texts, text => text is not null && text.StartsWith("DRIVE ", StringComparison.Ordinal) && text.Length > 6);
        Assert.InRange(Assert.Single(window.All<ProgressBar>()).Value, 0, 1);

        widget.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        window.Close();
    });

    private sealed class Visible : IOverlayState
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public bool IsVisible => true;

        public bool IsPanelOpen => true;

        public string PanelHotkeyText => string.Empty;
    }
}

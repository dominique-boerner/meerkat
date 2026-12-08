using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Meerkat.App.Security;

/// <summary>
/// The question whether the key of a host is to be trusted. Everything but the button that says so answers
/// no: Enter, Escape, closing the window, and giving up on the connection.
/// </summary>
public sealed class HostKeyWindow : Window
{
    private bool _trusted;

    public HostKeyWindow(string title, string question)
    {
        Title = "Meerkat";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;

        // The panel of Meerkat stays above other windows, so the question has to as well.
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // "No" is the default, so that a key is never trusted by a key press meant for something else.
        Decline = new Button { Content = "Do not trust", IsDefault = true, IsCancel = true };
        Decline.Click += (_, _) => Close();
        Trust = new Button { Content = "Trust this key", Margin = new Thickness(0, 0, 8, 0) };
        Trust.Click += (_, _) =>
        {
            _trusted = true;
            Close();
        };

        // Selectable, so that a fingerprint can be copied to compare it.
        var text = new SelectableTextBlock { Text = question, TextWrapping = TextWrapping.Wrap };
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 14 },
                text,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { Trust, Decline },
                },
            },
        };
        this[!BackgroundProperty] = this.GetResourceObservable("Overlay.SurfaceSolid").ToBinding();
        this[!ForegroundProperty] = this.GetResourceObservable("Overlay.Text").ToBinding();
        Opened += (_, _) => Decline.Focus();
    }

    public Button Trust { get; }

    public Button Decline { get; }

    /// <summary>Shows the question and waits for the answer. Has to be called on the UI thread.</summary>
    public async Task<bool> AskAsync(CancellationToken cancellationToken)
    {
        var answer = new TaskCompletionSource<bool>();
        Closed += (_, _) => answer.TrySetResult(_trusted);
        Show();
        Activate();

        // Whoever asked gave up: the question goes away, and nothing is trusted.
        await using var registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(() =>
        {
            _trusted = false;
            Close();
        }));
        return await answer.Task;
    }
}

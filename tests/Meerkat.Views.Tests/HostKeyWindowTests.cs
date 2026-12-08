using Avalonia.Controls;
using Avalonia.Input;
using Meerkat.App.Security;

namespace Meerkat.Views.Tests;

public class HostKeyWindowTests
{
    private const string Question = "build-01 is not in your known_hosts yet. It presents:\n\nssh-ed25519 SHA256:abc\n\nTrust this key and connect?";

    [Fact]
    public Task Question_ShowsTheFingerprint_AndWaitsOnTheButtonThatSaysNo() => Headless.Run(() =>
    {
        var (window, answer) = Ask();

        Assert.Contains(window.Visible<TextBlock>(), text => text.Text == "Changed host key");
        Assert.Contains(window.Visible<SelectableTextBlock>(), text => text.Text == Question);
        Assert.Same(window.Decline, window.Focused());
        Assert.False(answer.IsCompleted);
        window.Close();
    });

    [Fact]
    public Task OnlyTheButtonThatSaysSo_TrustsTheKey() => Headless.Run(() =>
    {
        var (window, answer) = Ask();

        window.Click(window.Trust);

        Assert.True(answer.IsCompletedSuccessfully);
        Assert.True(answer.Result);
        Assert.False(window.IsVisible);
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    public Task EnterAndEscape_AnswerNo(Key key) => Headless.Run(() =>
    {
        var (window, answer) = Ask();

        window.Press(key);

        Assert.True(answer.IsCompletedSuccessfully);
        Assert.False(answer.Result);
    });

    [Fact]
    public Task ClosingTheWindow_AnswersNo() => Headless.Run(() =>
    {
        var (window, answer) = Ask();

        window.Close();
        Headless.Settle();

        Assert.True(answer.IsCompletedSuccessfully);
        Assert.False(answer.Result);
    });

    [Fact]
    public Task GivingUpOnTheConnection_TakesTheQuestionAway_AndTrustsNothing() => Headless.Run(() =>
    {
        using var cancellation = new CancellationTokenSource();
        var (window, answer) = Ask(cancellation.Token);

        cancellation.Cancel();
        Headless.Settle();

        Assert.False(window.IsVisible);
        Assert.True(answer.IsCompletedSuccessfully);
        Assert.False(answer.Result);
    });

    private static (HostKeyWindow Window, Task<bool> Answer) Ask(CancellationToken cancellationToken = default)
    {
        var window = new HostKeyWindow("Changed host key", Question);
        var answer = window.AskAsync(cancellationToken);
        Headless.Settle(window);
        return (window, answer);
    }
}

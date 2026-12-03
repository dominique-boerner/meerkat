using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Meerkat.App.Diagnostics;
using Meerkat.App.Interop;
using Meerkat.App.Security;
using Meerkat.App.Startup;
using Meerkat.Platform.Remote;
using Meerkat.Ssh;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.App.Linux.Tests;

/// <summary>The question about a host key seen for the first time.</summary>
public sealed class HostKeyWindowTests : IDisposable
{
    private static readonly string[] Fingerprints = ["ssh-ed25519 SHA256:OQ8c8uEoqRfFsq88dVrKoC9I0eSDzipM+D5umO6RqyU"];

    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public Task Trusting_TakesTheTrustButton() => Answering(
        window => Headless.Click(window, Button(window, "TrustHostKey")),
        trusted: true);

    [Fact]
    public Task Cancelling_Refuses() => Answering(
        window => Headless.Click(window, Button(window, "RefuseHostKey")),
        trusted: false);

    // Only pressed, not released: the first closes the window, and a closed window takes no more keys.
    [Fact]
    public Task Enter_Refuses() => Answering(
        window => window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null),
        trusted: false);

    [Fact]
    public Task Escape_Refuses() => Answering(
        window => window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null),
        trusted: false);

    [Fact]
    public Task ClosingTheWindow_Refuses() => Answering(window => window.Close(), trusted: false);

    [Fact]
    public async Task ACallThatIsGivenUp_ClosesTheQuestionAndRefuses()
    {
        using var givenUp = new CancellationTokenSource();
        await Answering(_ => givenUp.Cancel(), trusted: false, givenUp.Token);
    }

    [Fact]
    public Task TheClientOfTheApplication_HasSomebodyToAsk() => Headless.RunAsync(() =>
    {
        var errorLog = new ErrorLog(_folder.Combine("error.log"));
        var services = App.CreateServices(new AppHost(errorLog, new ApplicationRestart(), new RemoteCommandQueue()), () => { });
        using var provider = services.BuildServiceProvider();

        // Without it, no host that is new to known_hosts could ever be trusted from Meerkat.
        var client = Assert.IsType<OpenSshClient>(provider.GetRequiredService<ISshClient>());
        Assert.NotNull(client.ConfirmHostKey);
    });

    private static Button Button(Window window, string name) =>
        window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == name);

    private static Task Answering(Action<HostKeyWindow> answer, bool trusted, CancellationToken cancellationToken = default) => Headless.RunAsync(async () =>
    {
        HostKeyWindow? shown = null;
        void Remember(HostKeyWindow window) => shown = window;
        HostKeyWindow.Asked += Remember;
        try
        {
            var question = HostKeyWindow.AskAsync("build.example.org", Fingerprints, NoWindowSystem.Instance, cancellationToken);
            Headless.Settle();
            Assert.NotNull(shown);
            Headless.Settle(shown);
            Assert.False(question.IsCompleted);
            Assert.Contains(shown.GetVisualDescendants().OfType<SelectableTextBlock>(), block => block.Text == Fingerprints[0]);

            answer(shown);
            Headless.Settle();

            Assert.Equal(trusted, await question);
            Assert.False(shown.IsVisible);
        }
        finally
        {
            HostKeyWindow.Asked -= Remember;
        }
    });
}

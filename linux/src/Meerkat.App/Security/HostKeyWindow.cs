using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Meerkat.App.Interop;
using Meerkat.App.SettingsUi;

namespace Meerkat.App.Security;

/// <summary>Asks the user to confirm the key of a host that Meerkat connects to for the first time.</summary>
internal sealed class HostKeyWindow : Window
{
    public HostKeyWindow(string host, IReadOnlyList<string> fingerprints)
    {
        Title = "Meerkat – Unknown host";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        // The windows of Meerkat stay above others; the question must not open behind them.
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var trust = new Button { Name = "TrustHostKey", Content = "Trust and connect" };
        trust.Click += (_, _) =>
        {
            IsTrusted = true;
            Close();
        };

        // Enter and Esc refuse, so that a key is never trusted by a key press meant for something else.
        var cancel = new Button { Name = "RefuseHostKey", Content = "Cancel", IsDefault = true, IsCancel = true };
        cancel.Click += (_, _) => Close();
        Opened += (_, _) => cancel.Focus();

        var keys = new SelectableTextBlock
        {
            Name = "Fingerprints",
            Text = string.Join(Environment.NewLine, fingerprints),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
        };
        keys[!SelectableTextBlock.FontFamilyProperty] = keys.GetResourceObservable("Overlay.MonoFont").ToBinding();

        var command = new SelectableTextBlock
        {
            Text = "ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
        };
        command[!SelectableTextBlock.FontFamilyProperty] = command.GetResourceObservable("Overlay.MonoFont").ToBinding();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = $"{host} is not in your known_hosts yet. It presents:", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold },
                keys,
                new TextBlock { Text = "Trust it only if this is the fingerprint the machine itself reports, for instance there with:", TextWrapping = TextWrapping.Wrap },
                command,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { trust, cancel },
                },
            },
        };
        this[!BackgroundProperty] = this.GetResourceObservable("Overlay.SurfaceSolid").ToBinding();
    }

    /// <summary>False until the user chose to trust the key; closing the window any other way leaves it so.</summary>
    public bool IsTrusted { get; private set; }

    /// <summary>
    /// Shows the question and waits for the answer. May be called from any thread. A call that is given up
    /// closes the window, which counts as a refusal.
    /// </summary>
    public static Task<bool> AskAsync(string host, IReadOnlyList<string> fingerprints, IWindowSystem windowSystem, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var window = new HostKeyWindow(host, fingerprints);
            var answer = new TaskCompletionSource<bool>();
            window.Closed += (_, _) => answer.TrySetResult(window.IsTrusted);

            // Asked from the settings, the question belongs to them; the panel may be closed at any moment.
            var settings = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows
                .OfType<SettingsWindow>()
                .FirstOrDefault(open => open.IsVisible);
            if (settings is not null)
            {
                _ = window.ShowDialog(settings);
            }
            else
            {
                window.Show();
            }

            windowSystem.Activate(window);
            Asked?.Invoke(window);
            using var givenUp = cancellationToken.Register(() => Dispatcher.UIThread.Post(window.Close));
            return await answer.Task;
        });

    /// <summary>Raised once a question is on the screen; tests answer it through this.</summary>
    internal static event Action<HostKeyWindow>? Asked;
}

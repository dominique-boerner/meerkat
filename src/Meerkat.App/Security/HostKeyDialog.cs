using Avalonia.Threading;
using Meerkat.Ssh;

namespace Meerkat.App.Security;

/// <summary>Asks the user to confirm the key of a host that is new to known_hosts, or differs from the one there.</summary>
internal static class HostKeyDialog
{
    public static Task<bool> AskAsync(HostKeyOffer offer, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(() => new HostKeyWindow(offer.Title, offer.Question).AskAsync(cancellationToken));
}

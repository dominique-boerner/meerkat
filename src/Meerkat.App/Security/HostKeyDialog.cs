using Avalonia.Threading;
using Meerkat.Ssh;

namespace Meerkat.App.Security;

/// <summary>Asks the user to confirm the key of a host that Meerkat connects to for the first time.</summary>
internal static class HostKeyDialog
{
    public static Task<bool> AskAsync(HostKeyOffer offer, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(() => new HostKeyWindow(offer.Question).AskAsync(cancellationToken));
}

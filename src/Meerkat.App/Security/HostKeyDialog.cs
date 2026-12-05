using System.Windows;
using Meerkat.Ssh;

namespace Meerkat.App.Security;

/// <summary>Asks the user to confirm the key of a host that Meerkat connects to for the first time.</summary>
internal static class HostKeyDialog
{
    public static Task<bool> AskAsync(HostKeyOffer offer, CancellationToken cancellationToken) =>
        Application.Current.Dispatcher.InvokeAsync(() => Ask(offer), System.Windows.Threading.DispatcherPriority.Normal, cancellationToken).Task;

    private static bool Ask(HostKeyOffer offer)
    {
        // The panel of Meerkat stays above other windows; without an owner that does as well, the question
        // could open behind it.
        var owner = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Opacity = 0,
            Width = 1,
            Height = 1,
            ShowInTaskbar = false,
            Topmost = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        owner.Show();
        try
        {
            // "No" is the default, so that a key is never trusted by a key press meant for something else.
            return MessageBox.Show(owner, offer.Question, "Meerkat", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                == MessageBoxResult.Yes;
        }
        finally
        {
            owner.Close();
        }
    }
}

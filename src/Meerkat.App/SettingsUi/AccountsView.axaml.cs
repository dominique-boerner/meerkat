using Avalonia.Controls;
using Avalonia.Interactivity;
using Meerkat.Abstractions.Accounts;

namespace Meerkat.App.SettingsUi;

public partial class AccountsView : UserControl
{
    public AccountsView() => InitializeComponent();

    // The dialog for a file belongs to the window, so the view asks for it and hands the page what was chosen.
    private async void OnChooseNewKeyFile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AccountsPageViewModel page && await ChooseAsync() is { } file)
        {
            page.SetKeyFile(file.Name, file.Content);
        }
    }

    private async void OnChooseRenewedKeyFile(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is AccountViewModel account && await ChooseAsync() is { } file)
        {
            account.SetKeyFile(file.Name, file.Content);
        }
    }

    private async Task<(string Name, string Content)?> ChooseAsync()
    {
        try
        {
            return await AccountKeyFiles.ChooseAsync(this);
        }
        catch (IOException)
        {
            // A file that cannot be read is none that was chosen: the field goes on saying that there is none.
            return null;
        }
    }
}

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Meerkat.Abstractions.Accounts;

namespace Meerkat.Storybook;

internal sealed partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // What a story cannot bring in XAML and the app would give it: the accounts of the user.
        Resources[StoryAccounts.Key] = new StoryAccounts();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
        {
            var book = new StorybookViewModel(
                Stories.Read(),
                typeof(AccountInput).Assembly.GetName().Version?.ToString(3) ?? string.Empty,
                new TypingPause(),
                Program.Story,
                Program.Look);

            // The page around the stories has the look that is chosen; side by side, it is dark.
            RequestedThemeVariant = book.PageLook;
            book.PropertyChanged += (_, changed) =>
            {
                if (changed.PropertyName == nameof(StorybookViewModel.PageLook))
                {
                    RequestedThemeVariant = book.PageLook;
                }
            };
            lifetime.MainView = new StoryPage { DataContext = book };
        }

        base.OnFrameworkInitializationCompleted();
    }
}

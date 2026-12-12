using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;

namespace Meerkat.Storybook;

internal static class Program
{
    /// <summary>What the address of the page asked for: the story to begin with, and the look.</summary>
    public static string? Story { get; private set; }

    public static string? Look { get; private set; }

    private static Task Main(string[] args)
    {
        Story = args.ElementAtOrDefault(0);
        Look = args.ElementAtOrDefault(1);
        return AppBuilder.Configure<App>().WithInterFont().StartBrowserAppAsync("out");
    }
}

/// <summary>
/// The components a plugin builds its pages from, live in the browser: the examples of the page
/// "Components" of the documentation, drawn with the theme of the contracts, in the look that is
/// chosen, and drawn anew as their XAML is changed.
/// </summary>
internal sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;

        // What a story cannot bring in XAML and the app would give it: the accounts of the user.
        Resources[StoryAccounts.Key] = new StoryAccounts();
        Styles.Add(new StyleInclude(new Uri("avares://Meerkat.Storybook/"))
        {
            Source = new Uri("avares://Meerkat.Abstractions/Themes/OverlayTheme.axaml"),
        });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
        {
            lifetime.MainView = StoryPage.Create(Stories.Read(), look => RequestedThemeVariant = look, Program.Story, Program.Look);
        }

        base.OnFrameworkInitializationCompleted();
    }
}

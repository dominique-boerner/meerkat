using System.Globalization;
using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Views;

namespace Meerkat.Widgets.Git.Settings;

/// <summary>
/// What can be set about the Git widget. The sign-in and the projects are a form and a list, which the
/// widget draws itself in the section above the options; what is shown of the runs, how often the
/// provider is asked and a server of one's own are options the shell draws.
/// </summary>
public sealed class GitSettingsPage(GitSettingsSource settingsSource, IGitProviderFactory providerFactory, IOverlayCommands? overlayCommands = null) : IWidgetSettings
{
    private GitSettingsPageViewModel? _viewModel;

    public event EventHandler? Changed;

    public string Description => "Which repositories show their runs, pull requests and reviews.";

    public string OptionsTitle => "Show";

    public IReadOnlyList<WidgetOption> Options
    {
        get
        {
            // The options are read when the settings open: from here on the page shows what is stored now.
            var page = _viewModel = CreateViewModel();
            var defaults = new GitWidgetSettings();

            return
            [
                new WidgetToggleOption
                {
                    Title = "Only runs I triggered",
                    Hint = "Leaves out the pipelines and workflow runs that others started.",
                    Default = defaults.OnlyMyBranches,
                    Get = () => page.OnlyMyBranches,
                    Set = value => page.OnlyMyBranches = value,
                },
                new WidgetTextOption
                {
                    Title = "Interval",
                    Hint = $"Seconds between two requests to the provider, at least {GitWidgetSettings.MinimumIntervalSeconds.ToString(CultureInfo.InvariantCulture)}.",
                    IsAdvanced = true,
                    IsCode = true,
                    Default = Seconds(defaults.IntervalSeconds),
                    Placeholder = Seconds(defaults.IntervalSeconds),
                    Get = () => Seconds(page.IntervalSeconds),
                    Set = text =>
                    {
                        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || !double.IsFinite(seconds))
                        {
                            return "Enter a number of seconds.";
                        }

                        // Less would be stored and then not kept to, which nobody could tell from the page.
                        if (seconds < GitWidgetSettings.MinimumIntervalSeconds)
                        {
                            return $"At least {Seconds(GitWidgetSettings.MinimumIntervalSeconds)} seconds.";
                        }

                        page.IntervalSeconds = seconds;
                        return null;
                    },
                },
                new WidgetTextOption
                {
                    Title = "Server URL",
                    Hint = "Only for a server of your own. Empty means gitlab.com or github.com, whichever you sign in to.",
                    IsAdvanced = true,
                    IsCode = true,
                    Placeholder = "https://git.example.com",

                    // The server of the provider itself is no choice of the user, so it reads as nothing entered.
                    Default = string.Empty,
                    Get = () => IsDefaultServer(page.ServerUrl) ? string.Empty : page.ServerUrl,
                    Set = text =>
                    {
                        var url = text.Trim();
                        page.ServerUrl = url.Length > 0 ? url
                            : page.Provider == GitProviderKind.GitHub ? GitWidgetSettings.DefaultGitHubUrl
                            : GitWidgetSettings.DefaultGitLabUrl;
                        return null;
                    },
                },
            ];
        }
    }

    /// <summary>The sign-in and the projects the widget shows, which an option cannot say.</summary>
    public Control CreateSection() => new GitSettingsView { DataContext = _viewModel ??= CreateViewModel() };

    private static string Seconds(double seconds) => seconds.ToString(CultureInfo.InvariantCulture);

    private static bool IsDefaultServer(string url) =>
        url.Trim().TrimEnd('/') is GitWidgetSettings.DefaultGitLabUrl or GitWidgetSettings.DefaultGitHubUrl or "";

    private GitSettingsPageViewModel CreateViewModel()
    {
        // The token is not among what is stored here: it is stored once a connection proved it works.
        var viewModel = new GitSettingsPageViewModel(settingsSource, providerFactory, overlayCommands);
        viewModel.Changed += (_, _) =>
        {
            settingsSource.Update(viewModel.ToSettings(), newToken: null);

            // The section may have changed what an option shows, such as the server that follows the provider.
            Changed?.Invoke(this, EventArgs.Empty);
        };
        return viewModel;
    }
}

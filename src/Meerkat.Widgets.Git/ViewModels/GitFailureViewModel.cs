using System.Globalization;
using Meerkat.Abstractions;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Widgets.Git.ViewModels;

public enum GitFailureIcon
{
    Error,
    Key,
    Clock,
}

/// <param name="AlertSeverity">How the shell should report the failure; null for states that are no problem, such as not being set up yet.</param>
public sealed record GitFailureViewModel(
    string Title,
    string Message,
    GitFailureIcon Icon,
    bool CanRenewToken,
    bool CanOpenSettings,
    WidgetSeverity? AlertSeverity)
{
    /// <summary>What the button that opens the settings says: what there is to do there, where that is one thing.</summary>
    public string SettingsLabel { get; init; } = "Settings";

    public static GitFailureViewModel NotConfigured(GitTerminology terminology) => new(
        $"Connect {terminology.ProviderName}",
        $"Choose an account in the settings to see your {terminology.PipelinesTitle.ToLowerInvariant()} and reviews.",
        GitFailureIcon.Key,
        CanRenewToken: false,
        CanOpenSettings: true,
        AlertSeverity: null)
    {
        SettingsLabel = "Choose account",
    };

    /// <param name="lastRefreshed">When data was last loaded successfully; null if never.</param>
    public static GitFailureViewModel From(Exception exception, GitTerminology terminology, DateTimeOffset? lastRefreshed)
    {
        var staleHint = lastRefreshed is { } time
            ? $" The last data from {FormatTime(time)} is still shown greyed out."
            : string.Empty;

        if (exception is not GitProviderException failure)
        {
            return new GitFailureViewModel(
                $"{terminology.ProviderName} request failed",
                exception.Message + staleHint,
                GitFailureIcon.Error,
                CanRenewToken: false,
                CanOpenSettings: true,
                WidgetSeverity.Error);
        }

        return failure.Kind switch
        {
            GitFailureKind.Unauthorized => new GitFailureViewModel(
                "Access token expired or invalid",
                failure.Message + staleHint,
                GitFailureIcon.Key,
                CanRenewToken: true,
                CanOpenSettings: true,
                WidgetSeverity.Error),

            // A rate limit resolves itself; it is worth a hint, not an alarm.
            GitFailureKind.RateLimited => new GitFailureViewModel(
                $"{terminology.ProviderName}: rate limit reached",
                failure.RetryAt is { } retryAt
                    ? $"Next refresh at {FormatTime(retryAt)}. The widget pauses until then."
                    : "The widget pauses and tries again later.",
                GitFailureIcon.Clock,
                CanRenewToken: false,
                CanOpenSettings: false,
                WidgetSeverity.Warning),
            GitFailureKind.Unreachable => new GitFailureViewModel(
                $"{terminology.ProviderName} is not reachable",
                failure.Message + staleHint,
                GitFailureIcon.Error,
                CanRenewToken: false,
                CanOpenSettings: true,
                WidgetSeverity.Error),
            _ => new GitFailureViewModel(
                $"{terminology.ProviderName} request failed",
                failure.Message + staleHint,
                GitFailureIcon.Error,
                CanRenewToken: false,
                CanOpenSettings: true,
                WidgetSeverity.Error),
        };
    }

    private static string FormatTime(DateTimeOffset time) => time.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
}

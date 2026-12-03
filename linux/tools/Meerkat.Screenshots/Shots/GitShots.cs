using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Git.ViewModels;
using Meerkat.Widgets.Git.Views;

namespace Meerkat.Screenshots.Shots;

/// <summary>The Git widget with made-up data: its tabs, its failure cards and its settings page.</summary>
internal sealed class GitShots : IShots
{
    // The panel at its default width, without the rail and the margins around a page.
    private const double PageWidth = 584;

    private const string DemoClientId = "4f2a9c1d7e8b45a0b6c3d2e1f0a98765.access";

    public IEnumerable<Shot> Shots() =>
    [
        Widget("git-widget", GitTab.Pipelines),
        Widget("git-widget-reviews", GitTab.ReviewRequests),

        // The narrowest the panel can be made.
        Widget("git-widget-narrow", GitTab.Pipelines, width: 424),
        Widget("git-widget-schedules", GitTab.Schedules),
        Failure("git-widget-not-configured", null, loadFirst: false),
        Failure("git-widget-token-expired", new GitProviderException(GitFailureKind.Unauthorized, "GitLab rejected the access token."), loadFirst: true),
        Failure(
            "git-widget-rate-limit",
            new GitProviderException(GitFailureKind.RateLimited, "Too many requests.", new DateTimeOffset(DateTime.Today.AddHours(14).AddMinutes(30))),
            loadFirst: false),
        Failure("git-widget-unreachable", new GitProviderException(GitFailureKind.Unreachable, "The server did not answer in time."), loadFirst: false),
        RetryFailed(),
        PluginActions("git-widget-plugin-actions", GitTab.Pipelines),
        PluginActions("git-widget-plugin-actions-schedules", GitTab.Schedules),
        Settings("git-settings", hasToken: true, null),
        Settings("git-settings-empty", hasToken: false, null, hasProjects: false),
        Settings("git-settings-failed", hasToken: true, new GitProviderException(GitFailureKind.Unauthorized, "GitLab rejected the access token.")),

        // The section for a server behind Cloudflare Access: set up, being filled in, and refused.
        Settings("git-settings-cloudflare", hasToken: true, null, cloudflareClientId: DemoClientId, hasCloudflareSecret: true),
        Settings("git-settings-cloudflare-empty", hasToken: false, null, hasProjects: false, openCloudflare: true),
        Settings(
            "git-settings-cloudflare-blocked",
            hasToken: true,
            new GitProviderException(GitFailureKind.Other, "Blocked by Cloudflare Access: check the service token."),
            cloudflareClientId: DemoClientId,
            hasCloudflareSecret: true),
    ];

    private static Shot Widget(string name, GitTab tab, double width = PageWidth)
    {
        var model = new Lazy<GitWidgetViewModel>(() => CreateWidget(new DemoFactory()));
        return new Shot(name, () => Page(model.Value))
        {
            Width = width,
            Prepare = async window =>
            {
                model.Value.Start();
                await model.Value.RefreshAsync(CancellationToken.None);
                model.Value.SelectTabCommand.Execute(model.Value.Tabs.First(candidate => candidate.Tab == tab));
            },
        };
    }

    private static Shot Failure(string name, Exception? failure, bool loadFirst)
    {
        var factory = new DemoFactory { HasProvider = failure is not null };
        var model = new Lazy<GitWidgetViewModel>(() => CreateWidget(factory));
        return new Shot(name, () => Page(model.Value))
        {
            Width = PageWidth,
            Prepare = async window =>
            {
                factory.Failure = loadFirst ? null : failure;
                model.Value.Start();
                await model.Value.RefreshAsync(CancellationToken.None);

                // Data loaded before the failure stays, greyed out.
                factory.Failure = failure;
                await model.Value.RefreshAsync(CancellationToken.None);
            },
        };
    }

    private static Shot RetryFailed()
    {
        var factory = new DemoFactory();
        var model = new Lazy<GitWidgetViewModel>(() => CreateWidget(factory));
        return new Shot("git-widget-retry-failed", () => Page(model.Value))
        {
            Width = PageWidth,
            Prepare = async window =>
            {
                model.Value.Start();
                await model.Value.RefreshAsync(CancellationToken.None);
                model.Value.ActionError = "Retry failed: the pipeline can no longer be run again.";
            },
        };
    }

    // A made-up plugin offers an action on failed runs, and has been asked about the first one.
    private static Shot PluginActions(string name, GitTab tab)
    {
        var errorLog = new ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-screenshots", "error.log"));
        var reports = new WidgetReports(errorLog);
        var apps = new MeerkatApps(reports, errorLog);
        apps.For("Acme.Hints").Reports.Actions.Add(new Contribution<WidgetReportContext>
        {
            Id = "why",
            Label = "Why?",
            AppliesTo = context => context.Report.Kind == GitWidgetViewModel.FailedPipelineKind,
            Run = (_, _) => Task.FromResult(WidgetActionResult.Success(
                "The database was not reachable when the tests started.",
                "Connection to db:5432 refused.")),
        });
        var source = new GitSettingsSource(new DemoSettings(), new DemoSecrets { Token = "demo" });
        var factory = new DemoFactory();
        var model = new Lazy<GitWidgetViewModel>(() =>
        {
            var created = new GitWidgetViewModel(factory, source, new Visible(), new NoCommands(), TimeProvider.System, apps.For(MeerkatApps.BuiltIn));
            var widget = new GitWidget(created, new GitSettingsPage(source, factory));
            reports.Attach(() => [new RunningWidget(widget, IsShared: true)]);
            return created;
        });
        return new Shot(name, () => Page(model.Value))
        {
            Width = PageWidth,
            Prepare = async window =>
            {
                model.Value.Start();
                await model.Value.RefreshAsync(CancellationToken.None);
                model.Value.SelectTabCommand.Execute(model.Value.Tabs.First(candidate => candidate.Tab == tab));
                reports.Refresh();
                var row = tab == GitTab.Schedules
                    ? model.Value.Schedules.First(candidate => candidate.IsFailed).ReportActions
                    : model.Value.Pipelines.First(candidate => candidate.IsFailed).ReportActions;
                await row.Actions[0].RunCommand.ExecuteAsync(null);
            },
        };
    }

    private static Shot Settings(
        string name,
        bool hasToken,
        Exception? failure,
        bool hasProjects = true,
        string cloudflareClientId = "",
        bool hasCloudflareSecret = false,
        bool openCloudflare = false) =>
        new(name, () =>
        {
            var secrets = new DemoSecrets { Token = hasToken ? "demo" : null, CloudflareSecret = hasCloudflareSecret ? "demo" : null };
            var settings = new DemoSettings { HasProjects = hasProjects, CloudflareClientId = cloudflareClientId };
            var source = new GitSettingsSource(settings, secrets);
            return new GitSettingsPage(source, new DemoFactory { Failure = failure }).CreateView();
        })
        {
            Width = 620,
            Prepare = window =>
            {
                if (openCloudflare && window.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(toggle => toggle.Name == "CloudflareToggle") is { } toggle)
                {
                    toggle.IsChecked = true;
                }

                return Task.CompletedTask;
            },
        };

    private static GitWidgetViewModel CreateWidget(DemoFactory factory)
    {
        var source = new GitSettingsSource(new DemoSettings(), new DemoSecrets { Token = "demo" });
        return new GitWidgetViewModel(factory, source, new Visible(), new NoCommands(), TimeProvider.System);
    }

    // Header and page, as the panel puts them above each other.
    private static StackPanel Page(GitWidgetViewModel model) => new()
    {
        Children =
        {
            new GitHeaderView { DataContext = model, Margin = new Thickness(0, 0, 0, 10) },
            new GitWidgetView { DataContext = model },
        },
    };

    private sealed class DemoSettings : IWidgetSettingsStore
    {
        public bool HasProjects { get; init; } = true;

        public string CloudflareClientId { get; init; } = string.Empty;

        public T Load<T>(string widgetId)
            where T : class, new() =>
            (T)(object)new GitWidgetSettings
            {
                Projects = HasProjects ? [new("1", "acme/shop-core"), new("2", "acme/shop-portal")] : [],
                CloudflareAccessClientId = CloudflareClientId,
            };

        public void Save<T>(string widgetId, T settings)
            where T : class
        {
        }
    }

    private sealed class DemoSecrets : IWidgetSecretStore
    {
        public string? Token { get; set; }

        public string? CloudflareSecret { get; set; }

        public string? Read(string key) => IsCloudflare(key) ? CloudflareSecret : Token;

        public void Write(string key, string secret) => Set(key, secret);

        public void Delete(string key) => Set(key, null);

        private static bool IsCloudflare(string key) => key.StartsWith("git/cloudflare-access/", StringComparison.Ordinal);

        private void Set(string key, string? secret)
        {
            if (IsCloudflare(key))
            {
                CloudflareSecret = secret;
            }
            else
            {
                Token = secret;
            }
        }
    }

    private sealed class Visible : IOverlayState
    {
        // Hidden, so that no polling loop competes with the shot.
        public bool IsVisible => false;

        public bool IsPanelOpen => false;

        public string PanelHotkeyText => "Ctrl+Alt+M";

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class NoCommands : IOverlayCommands
    {
        public void OpenSettings()
        {
        }

        public void OpenUrl(Uri url)
        {
        }
    }

    private sealed class DemoFactory : IGitProviderFactory
    {
        public bool HasProvider { get; init; } = true;

        public Exception? Failure { get; set; }

        public IGitProvider? Create(GitWidgetSettings settings, string? token, CloudflareAccessCredentials? cloudflareAccess = null) =>
            HasProvider && token is not null ? new DemoProvider(this, new DemoGitProvider(settings.Provider)) : null;
    }

    /// <summary>The demo data of the widget itself, which can be told to fail.</summary>
    private sealed class DemoProvider(DemoFactory factory, IGitProvider inner) : IGitProvider
    {
        public GitProviderKind Kind => inner.Kind;

        public Uri TokenPageUrl => inner.TokenPageUrl;

        public Task<string> GetUserNameAsync(CancellationToken cancellationToken) => Answer(inner.GetUserNameAsync(cancellationToken));

        public Task<IReadOnlyList<GitProject>> ListProjectsAsync(CancellationToken cancellationToken) => Answer(inner.ListProjectsAsync(cancellationToken));

        public Task<IReadOnlyList<PipelineRun>> ListPipelinesAsync(IReadOnlyList<GitProject> projects, bool onlyMine, CancellationToken cancellationToken) =>
            Answer(inner.ListPipelinesAsync(projects, onlyMine, cancellationToken));

        public Task<IReadOnlyList<PipelineSchedule>> ListSchedulesAsync(IReadOnlyList<GitProject> projects, CancellationToken cancellationToken) =>
            Answer(inner.ListSchedulesAsync(projects, cancellationToken));

        public Task<IReadOnlyList<PipelineStage>> GetStagesAsync(PipelineRun run, CancellationToken cancellationToken) =>
            Answer(inner.GetStagesAsync(run, cancellationToken));

        public Task<IReadOnlyList<FailedJob>> GetFailedJobsAsync(PipelineRun run, CancellationToken cancellationToken) =>
            Answer(inner.GetFailedJobsAsync(run, cancellationToken));

        public Task<IReadOnlyList<ChangeRequest>> ListReviewRequestsAsync(CancellationToken cancellationToken) => Answer(inner.ListReviewRequestsAsync(cancellationToken));

        public Task<IReadOnlyList<ChangeRequest>> ListMyChangeRequestsAsync(CancellationToken cancellationToken) => Answer(inner.ListMyChangeRequestsAsync(cancellationToken));

        public Task RetryAsync(PipelineRun run, CancellationToken cancellationToken) => inner.RetryAsync(run, cancellationToken);

        public void Dispose() => inner.Dispose();

        private Task<T> Answer<T>(Task<T> answer) => factory.Failure is null ? answer : Task.FromException<T>(factory.Failure);
    }
}

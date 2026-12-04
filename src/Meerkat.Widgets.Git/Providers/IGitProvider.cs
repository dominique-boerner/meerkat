namespace Meerkat.Widgets.Git.Providers;

/// <summary>
/// What the widget needs from a Git hosting service. GitLab and GitHub differ in vocabulary and API,
/// but both map onto pipelines with stages and change requests.
/// </summary>
public interface IGitProvider : IDisposable
{
    GitProviderKind Kind { get; }

    /// <summary>Page where the user can create or renew an access token.</summary>
    Uri TokenPageUrl { get; }

    Task<string> GetUserNameAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<GitProject>> ListProjectsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns the latest run per branch of the given projects, newest first. Not all of them: the newest of
    /// every project and every one that failed, filled up with the newest of the rest. A failure of a merged
    /// branch is not one of these, nor one on a tag that a newer tag made good; where it is listed all the same,
    /// it is marked as merged or superseded.
    /// </summary>
    Task<IReadOnlyList<PipelineRun>> ListPipelinesAsync(
        IReadOnlyList<GitProject> projects,
        bool onlyMine,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the schedules of the given projects with their last run, whoever owns them and whatever
    /// ran on their branch since.
    /// </summary>
    Task<IReadOnlyList<PipelineSchedule>> ListSchedulesAsync(IReadOnlyList<GitProject> projects, CancellationToken cancellationToken);

    Task<IReadOnlyList<PipelineStage>> GetStagesAsync(PipelineRun run, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the jobs of the run that failed, each with the end of its log. Not more than a few of
    /// them: where everything fails, the first ones tell why.
    /// </summary>
    Task<IReadOnlyList<FailedJob>> GetFailedJobsAsync(PipelineRun run, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChangeRequest>> ListReviewRequestsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ChangeRequest>> ListMyChangeRequestsAsync(CancellationToken cancellationToken);

    Task RetryAsync(PipelineRun run, CancellationToken cancellationToken);
}

public interface IGitProviderFactory
{
    /// <summary>Returns null when no access token is available yet.</summary>
    /// <param name="cloudflareAccess">Sent along to a server behind Cloudflare Access; null otherwise.</param>
    IGitProvider? Create(Settings.GitWidgetSettings settings, string? token, CloudflareAccessCredentials? cloudflareAccess = null);
}

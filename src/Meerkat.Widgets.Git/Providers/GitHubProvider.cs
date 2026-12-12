using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>
/// Talks to the GitHub REST API. The client's base address must point at the API root, i.e.
/// "https://api.github.com/" or ".../api/v3/" on GitHub Enterprise Server.
/// </summary>
public sealed class GitHubProvider(HttpClient client, Uri serverUrl, HttpClient? downloads = null) : IGitProvider
{
    private const int RunsSearched = 100;
    private const int RunsPerRepository = 30;
    private const int RunsOfABranchSearched = 20;
    private const int RunsShownPerRepository = 3;
    private const int MaxRuns = 8;
    private const int FailedJobsRead = 3;

    private readonly GitApiClient _api = new(client, "GitHub", downloads);

    // What is known about the refs of failed runs, and the default branch of each repository, which is asked once.
    private readonly RefLookups _refs = new();
    private readonly ConcurrentDictionary<string, string> _defaultBranches = new();
    private string? _userName;

    public GitProviderKind Kind => GitProviderKind.GitHub;

    public Uri TokenPageUrl => GitTokenPage.For(Kind, serverUrl);

    /// <summary>Tells how old an answer about a branch is.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    public async Task<string> GetUserNameAsync(CancellationToken cancellationToken)
    {
        if (_userName is null)
        {
            using var user = await _api.GetAsync("user", cancellationToken).ConfigureAwait(false);
            _userName = user.RootElement.GetText("login");
        }

        return _userName;
    }

    public async Task<IReadOnlyList<GitProject>> ListProjectsAsync(CancellationToken cancellationToken)
    {
        using var repositories = await _api.GetAsync("user/repos?sort=pushed&per_page=100", cancellationToken).ConfigureAwait(false);
        return [.. repositories.RootElement.Items()
            .Select(repository => repository.GetText("full_name"))
            .Select(fullName => new GitProject(fullName, fullName))];
    }

    public async Task<IReadOnlyList<PipelineRun>> ListPipelinesAsync(
        IReadOnlyList<GitProject> projects,
        bool onlyMine,
        CancellationToken cancellationToken)
    {
        var filter = onlyMine
            ? $"&actor={Uri.EscapeDataString(await GetUserNameAsync(cancellationToken).ConfigureAwait(false))}"
            : string.Empty;

        var perRepository = await Task.WhenAll(projects.Select(async project =>
        {
            using var runs = await _api
                .GetAsync($"repos/{project.Id}/actions/runs?per_page={RunsSearched}{filter}", cancellationToken)
                .ConfigureAwait(false);

            // A branch can have several workflows; each one has its own current state.
            var latest = runs.RootElement.GetObject("workflow_runs").Items()
                .Select(json => (
                    Run: ToRun(project, json),
                    BranchRepository: json.GetObject("head_repository").GetText("full_name"),
                    WorkflowId: json.GetText("workflow_id")))
                .GroupBy(found => (found.Run.Ref, WorkflowOf(found.Run, found.WorkflowId)))
                .Select(group => group.First())
                .ToList();

            // Only a failure raises the question whether its branch is merged, and into which one.
            var defaultBranch = latest.Any(found => found.Run.Status == PipelineStatus.Failed)
                ? await GetDefaultBranchAsync(project, cancellationToken).ConfigureAwait(false)
                : null;
            return latest.Select(found => ToLatestRun(found.Run, found.BranchRepository, found.WorkflowId, defaultBranch, onlyMine)).ToList();
        })).ConfigureAwait(false);

        return await RunSelection
            .SelectAsync(perRepository, RunsShownPerRepository, MaxRuns, _refs, ListTagsAsync, TimeProvider.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PipelineSchedule>> ListSchedulesAsync(
        IReadOnlyList<GitProject> projects,
        CancellationToken cancellationToken)
    {
        var perRepository = await Task.WhenAll(projects.Select(async project =>
        {
            using var runs = await _api
                .GetAsync($"repos/{project.Id}/actions/runs?event=schedule&per_page={RunsPerRepository}", cancellationToken)
                .ConfigureAwait(false);

            // GitHub has no schedules of their own: a workflow that was started by its schedule has one.
            // When it runs next is written in the workflow file only.
            var actionsPage = new Uri(serverUrl, $"/{project.Id}/actions").AbsoluteUri;
            return runs.RootElement.GetObject("workflow_runs").Items()
                .GroupBy(run => run.GetText("workflow_id"))
                .Select(group =>
                {
                    var lastRun = ToRun(project, group.First());
                    return new PipelineSchedule(
                        project, group.Key, lastRun.WorkflowName ?? string.Empty, lastRun.Ref, IsActive: true, NextRunAt: null, lastRun, actionsPage);
                })
                .ToList();
        })).ConfigureAwait(false);

        return [.. perRepository.SelectMany(schedules => schedules).OrderByDescending(schedule => schedule.LastRun?.UpdatedAt)];
    }

    public Task<IReadOnlyList<PipelineStage>> GetStagesAsync(PipelineRun run, CancellationToken cancellationToken) =>
        _refs.StagesAsync(run, token => ReadStagesAsync(run, token), cancellationToken);

    private async Task<IReadOnlyList<PipelineStage>> ReadStagesAsync(PipelineRun run, CancellationToken cancellationToken)
    {
        using var jobs = await _api
            .GetAsync($"repos/{run.Project.Id}/actions/runs/{run.Id}/jobs?per_page=100", cancellationToken)
            .ConfigureAwait(false);

        // GitHub has no stages; its jobs take that role.
        return [.. jobs.RootElement.GetObject("jobs").Items().Select(job =>
        {
            var status = ToStatus(job.GetText("status"), job.GetText("conclusion"));
            return new PipelineStage(job.GetText("name"), status, status == PipelineStatus.Failed ? job.GetText("html_url") : null);
        })];
    }

    public async Task<IReadOnlyList<FailedJob>> GetFailedJobsAsync(PipelineRun run, CancellationToken cancellationToken)
    {
        using var jobs = await _api
            .GetAsync($"repos/{run.Project.Id}/actions/runs/{run.Id}/jobs?filter=latest&per_page=100", cancellationToken)
            .ConfigureAwait(false);
        var failed = jobs.RootElement.GetObject("jobs").Items()
            .Where(job => ToStatus(job.GetText("status"), job.GetText("conclusion")) == PipelineStatus.Failed)
            .Take(FailedJobsRead)
            .Select(job => (Id: job.GetText("id"), Name: job.GetText("name"), Reason: FailedStep(job)))
            .ToList();

        // GitHub answers with a redirect to where the log lies; the client follows it without the token.
        return await Task.WhenAll(failed.Select(async job =>
        {
            try
            {
                var log = await _api.GetTextAsync($"repos/{run.Project.Id}/actions/jobs/{job.Id}/logs", cancellationToken).ConfigureAwait(false);
                return FailedJob.WithLog(job.Name, log, job.Reason);
            }
            catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
            {
                // One log that may not be read must not cost what the other jobs wrote.
                return new FailedJob(job.Name, string.Empty, $"Its log could not be read: {exception.Message}") { Reason = job.Reason };
            }
        })).ConfigureAwait(false);
    }

    /// <summary>The step a job failed in, which GitHub names with the job; null where it names none.</summary>
    private static string? FailedStep(JsonElement job)
    {
        var step = job.GetObject("steps").Items().FirstOrDefault(step => step.GetText("conclusion") is "failure" or "timed_out");
        return step.GetText("name") is { Length: > 0 } name ? $"in the step \"{name}\"" : null;
    }

    public Task<IReadOnlyList<ChangeRequest>> ListReviewRequestsAsync(CancellationToken cancellationToken) =>
        SearchPullRequestsAsync("is:pr is:open review-requested:@me", cancellationToken);

    public Task<IReadOnlyList<ChangeRequest>> ListMyChangeRequestsAsync(CancellationToken cancellationToken) =>
        SearchPullRequestsAsync("is:pr is:open author:@me", cancellationToken);

    public Task RetryAsync(PipelineRun run, CancellationToken cancellationToken) =>
        _api.PostAsync($"repos/{run.Project.Id}/actions/runs/{run.Id}/rerun-failed-jobs", cancellationToken);

    public void Dispose()
    {
        client.Dispose();
        downloads?.Dispose();
    }

    /// <summary>Returns null where the repository does not tell.</summary>
    private async Task<string?> GetDefaultBranchAsync(GitProject project, CancellationToken cancellationToken)
    {
        if (_defaultBranches.TryGetValue(project.Id, out var known))
        {
            return known;
        }

        try
        {
            using var repository = await _api.GetAsync($"repos/{project.Id}", cancellationToken).ConfigureAwait(false);
            var name = repository.RootElement.GetText("default_branch");
            return name.Length > 0 ? _defaultBranches[project.Id] = name : null;
        }
        catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
        {
            return null;
        }
    }

    /// <param name="branchRepository">The repository the branch is in; a fork for a pull request from one.</param>
    /// <param name="defaultBranch">Of the project; null if unknown, and then nothing counts as merged.</param>
    /// <param name="onlyMine">
    /// Whether GitHub was asked for the runs of one person, and so left out the run someone else started afterwards.
    /// </param>
    private LatestRun ToLatestRun(PipelineRun run, string branchRepository, string workflowId, string? defaultBranch, bool onlyMine)
    {
        var repository = branchRepository.Length > 0 ? branchRepository : run.Project.Id;
        var isOwn = string.Equals(repository, run.Project.Id, StringComparison.OrdinalIgnoreCase);
        var isDefault = run.Ref.Length == 0 || (isOwn && run.Ref == defaultBranch);
        return new LatestRun(
            run,
            repository,
            WorkflowOf(run, workflowId),
            isDefault ? null : token => AskAboutRefAsync(run, repository, defaultBranch, token))
        {
            IsOvertakenAsync = onlyMine && workflowId.Length > 0 && run.Ref.Length > 0
                ? token => IsOvertakenAsync(run, repository, workflowId, token)
                : null,
        };
    }

    // A workflow is known by its id: once it is renamed, the runs under the old name are still its runs.
    private static string WorkflowOf(PipelineRun run, string workflowId) =>
        workflowId.Length > 0 ? workflowId : run.WorkflowName ?? string.Empty;

    /// <summary>
    /// Whether a later run of the same workflow took the place of this one on its branch, whoever started it. Where
    /// the question cannot be answered the run counts as the latest: a failure is not to be hidden on a guess.
    /// </summary>
    private async Task<bool> IsOvertakenAsync(PipelineRun run, string repository, string workflowId, CancellationToken cancellationToken)
    {
        try
        {
            using var runs = await _api
                .FindAsync(
                    $"repos/{run.Project.Id}/actions/workflows/{Uri.EscapeDataString(workflowId)}/runs?branch={Uri.EscapeDataString(run.Ref)}&per_page={RunsOfABranchSearched}",
                    cancellationToken)
                .ConfigureAwait(false);

            // The list is newest first, so what stands before this run came after it. A fork may have a branch of
            // the same name, whose runs say nothing about this one.
            return (runs?.RootElement.GetObject("workflow_runs").Items() ?? [])
                .TakeWhile(other => other.GetText("id") != run.Id)
                .Select(other => other.GetObject("head_repository").GetText("full_name"))
                .Any(name => string.Equals(name.Length > 0 ? name : run.Project.Id, repository, StringComparison.OrdinalIgnoreCase));
        }
        catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
        {
            return false;
        }
    }

    /// <summary>
    /// What became of the branch or tag a run was started for. Where the question cannot be answered it
    /// counts as open: a failure is not to be hidden on a guess.
    /// </summary>
    private async Task<RefAnswer> AskAboutRefAsync(
        PipelineRun run,
        string repository,
        string? defaultBranch,
        CancellationToken cancellationToken)
    {
        var isOwn = string.Equals(repository, run.Project.Id, StringComparison.OrdinalIgnoreCase);
        try
        {
            using var branch = await _api
                .FindAsync($"repos/{repository}/branches/{Uri.EscapeDataString(run.Ref)}", cancellationToken)
                .ConfigureAwait(false);
            if (branch is null)
            {
                using var tag = await _api
                    .FindAsync($"repos/{run.Project.Id}/git/ref/tags/{ToPath(run.Ref)}", cancellationToken)
                    .ConfigureAwait(false);
                if (tag is null)
                {
                    return new(RefState.Gone, IsLasting: true);
                }

                // A tag of the same name says nothing about the branch of a fork.
                return new(isOwn ? RefState.Tag : RefState.Open);
            }

            if (defaultBranch is null)
            {
                return new(RefState.Open);
            }

            // GitHub has no "merged" for a branch. A branch that is only behind the default branch has nothing
            // the default branch lacks; "owner:branch" names the branch of a fork.
            var head = isOwn ? ToPath(run.Ref) : $"{Uri.EscapeDataString(repository.Split('/')[0])}:{ToPath(run.Ref)}";
            using var comparison = await _api
                .FindAsync($"repos/{run.Project.Id}/compare/{ToPath(defaultBranch)}...{head}?per_page=1", cancellationToken)
                .ConfigureAwait(false);
            return comparison?.RootElement.GetText("status") == "behind"
                ? new(RefState.Merged, IsLasting: true)
                : new(RefState.Open);
        }
        catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
        {
            return new(RefState.Open);
        }
    }

    /// <summary>The names of the tags of a repository; none where it does not tell.</summary>
    private async Task<IReadOnlySet<string>> ListTagsAsync(GitProject project, CancellationToken cancellationToken)
    {
        const string prefix = "refs/tags/";
        try
        {
            using var tags = await _api
                .FindAsync($"repos/{project.Id}/git/matching-refs/tags/", cancellationToken)
                .ConfigureAwait(false);
            return (tags?.RootElement.Items() ?? [])
                .Select(tag => tag.GetText("ref"))
                .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
                .Select(name => name[prefix.Length..])
                .ToHashSet(StringComparer.Ordinal);
        }
        catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
        {
            return new HashSet<string>();
        }
    }

    // The slashes of a ref are part of the path.
    private static string ToPath(string name) => string.Join('/', name.Split('/').Select(Uri.EscapeDataString));

    private async Task<IReadOnlyList<ChangeRequest>> SearchPullRequestsAsync(string query, CancellationToken cancellationToken)
    {
        using var result = await _api
            .GetAsync($"search/issues?q={Uri.EscapeDataString(query)}&sort=updated&per_page=20", cancellationToken)
            .ConfigureAwait(false);
        return [.. result.RootElement.GetObject("items").Items().Select(ToChangeRequest)];
    }

    private static PipelineRun ToRun(GitProject project, JsonElement run) => new(
        project,
        run.GetText("id"),
        $"#{run.GetText("run_number")}",
        run.GetText("head_branch"),
        run.GetText("name"),
        ToStatus(run.GetText("status"), run.GetText("conclusion")),
        run.GetTime("updated_at") ?? DateTimeOffset.MinValue,
        run.GetTime("run_started_at") ?? run.GetTime("created_at"),
        run.GetText("html_url"));

    private static ChangeRequest ToChangeRequest(JsonElement pullRequest)
    {
        // The search result names the repository only through its API address ".../repos/owner/name".
        const string marker = "/repos/";
        var repositoryUrl = pullRequest.GetText("repository_url");
        var markerIndex = repositoryUrl.LastIndexOf(marker, StringComparison.Ordinal);
        return new ChangeRequest(
            markerIndex >= 0 ? repositoryUrl[(markerIndex + marker.Length)..] : string.Empty,
            $"#{pullRequest.GetText("number")}",
            pullRequest.GetText("title"),
            pullRequest.GetObject("user").GetText("login"),
            pullRequest.GetTime("updated_at") ?? DateTimeOffset.MinValue,
            pullRequest.GetText("html_url"));
    }

    private static PipelineStatus ToStatus(string status, string conclusion) => status switch
    {
        "completed" => conclusion switch
        {
            "success" => PipelineStatus.Success,
            "failure" or "timed_out" or "startup_failure" => PipelineStatus.Failed,
            "action_required" => PipelineStatus.Waiting,
            _ => PipelineStatus.Canceled,
        },
        "in_progress" => PipelineStatus.Running,
        _ => PipelineStatus.Waiting,
    };
}

using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>Talks to the GitLab REST API (v4). The client's base address must point at ".../api/v4/".</summary>
public sealed class GitLabProvider(HttpClient client, Uri serverUrl, HttpClient? downloads = null) : IGitProvider
{
    private const int PipelinesSearched = 100;
    private const int PipelinesPerProject = 30;
    private const int BranchesPerProject = 3;
    private const int MaxPipelines = 8;
    private const int SchedulesPerProject = 20;
    private const int FailedJobsRead = 3;

    // A pipeline, the one it started, and the one that one started: deeper than that nobody builds them on purpose.
    private const int MaxPipelineDepth = 3;

    private const string MergeRequestRefs = "refs/merge-requests/";

    private readonly GitApiClient _api = new(client, "GitLab", downloads);

    // What is known about the refs of failed runs, and which branches are the default ones, which stays.
    private readonly RefLookups _refs = new();
    private readonly ConcurrentDictionary<(string ProjectId, string Branch), bool> _defaultBranches = new();
    private string? _userName;

    public GitProviderKind Kind => GitProviderKind.GitLab;

    public Uri TokenPageUrl => GitTokenPage.For(Kind, serverUrl);

    /// <summary>Tells how old an answer about a branch is.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    public async Task<string> GetUserNameAsync(CancellationToken cancellationToken)
    {
        if (_userName is null)
        {
            using var user = await _api.GetAsync("user", cancellationToken).ConfigureAwait(false);
            _userName = user.RootElement.GetText("username");
        }

        return _userName;
    }

    public async Task<IReadOnlyList<GitProject>> ListProjectsAsync(CancellationToken cancellationToken)
    {
        using var projects = await _api
            .GetAsync("projects?membership=true&simple=true&archived=false&order_by=last_activity_at&per_page=100", cancellationToken)
            .ConfigureAwait(false);
        return [.. projects.RootElement.Items()
            .Select(project => new GitProject(project.GetText("id"), project.GetText("path_with_namespace")))];
    }

    public async Task<IReadOnlyList<PipelineRun>> ListPipelinesAsync(
        IReadOnlyList<GitProject> projects,
        bool onlyMine,
        CancellationToken cancellationToken)
    {
        var filter = onlyMine
            ? $"&username={Uri.EscapeDataString(await GetUserNameAsync(cancellationToken).ConfigureAwait(false))}"
            : string.Empty;

        var perProject = await Task.WhenAll(projects.Select(async project =>
        {
            using var pipelines = await _api
                .GetAsync(
                    $"projects/{Uri.EscapeDataString(project.Id)}/pipelines?per_page={PipelinesSearched}&order_by=updated_at{filter}",
                    cancellationToken)
                .ConfigureAwait(false);

            // The list is newest first, so the first entry per branch is that branch's current state.
            return pipelines.RootElement.Items()
                .Select(pipeline => (Run: ToRun(project, pipeline), Source: pipeline.GetText("source")))
                .GroupBy(found => found.Run.Ref)
                .Select(group => group.First())
                .Select(found => ToLatestRun(found.Run, found.Source))
                .ToList();
        })).ConfigureAwait(false);

        return await RunSelection
            .SelectAsync(perProject, BranchesPerProject, MaxPipelines, _refs, ListTagsAsync, TimeProvider.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PipelineSchedule>> ListSchedulesAsync(
        IReadOnlyList<GitProject> projects,
        CancellationToken cancellationToken)
    {
        var perProject = await Task.WhenAll(projects.Select(async project =>
        {
            try
            {
                return await ListSchedulesAsync(project, cancellationToken).ConfigureAwait(false);
            }
            catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
            {
                // Schedules need more rights than pipelines do. A project that keeps them to itself
                // must not take the pipelines and reviews of all projects down with it.
                return [];
            }
        })).ConfigureAwait(false);

        return [.. perProject
            .SelectMany(schedules => schedules)
            .OrderByDescending(schedule => schedule.LastRun?.UpdatedAt ?? DateTimeOffset.MinValue)];
    }

    public Task<IReadOnlyList<PipelineStage>> GetStagesAsync(PipelineRun run, CancellationToken cancellationToken) =>
        _refs.StagesAsync(run, token => ReadStagesAsync(run, token), cancellationToken);

    private async Task<IReadOnlyList<PipelineStage>> ReadStagesAsync(PipelineRun run, CancellationToken cancellationToken)
    {
        var pipelineUrl = $"projects/{Uri.EscapeDataString(run.Project.Id)}/pipelines/{run.Id}";
        using var jobs = await _api.GetAsync($"{pipelineUrl}/jobs?per_page=100", cancellationToken).ConfigureAwait(false);

        // A job that starts another pipeline is no job to GitLab but a bridge, and listed apart. Without
        // them a pipeline that failed in the one it started would show no stage that failed.
        using var bridges = await FindBridgesAsync($"{pipelineUrl}/bridges?per_page=100", cancellationToken).ConfigureAwait(false);

        // Jobs and bridges are created stage by stage and number from the same sequence, so ascending
        // ids give the order in which stages run.
        return [.. jobs.RootElement.Items()
            .Concat(bridges?.RootElement.Items() ?? [])
            .OrderBy(Id)
            .GroupBy(job => job.GetText("stage"))
            .Select(stage => ToStage(stage.Key, [.. stage]))];
    }

    public async Task<IReadOnlyList<FailedJob>> GetFailedJobsAsync(PipelineRun run, CancellationToken cancellationToken)
    {
        var found = new List<FoundJob>();
        await FindFailedJobsAsync(run.Project.Id, run.Id, startedBy: string.Empty, depth: 0, found, cancellationToken).ConfigureAwait(false);

        // The job that failed first comes first: what fails after it often only follows from it.
        var failed = found.OrderBy(job => job.Id).Take(FailedJobsRead).ToList();
        return await Task.WhenAll(failed.Select(async job =>
        {
            if (job.Note is not null)
            {
                return new FailedJob(job.Name, string.Empty, job.Note);
            }

            try
            {
                var log = await _api
                    .GetTextAsync($"projects/{Uri.EscapeDataString(job.ProjectId)}/jobs/{job.Id}/trace", cancellationToken)
                    .ConfigureAwait(false);
                return FailedJob.WithLog(job.Name, log, job.Reason);
            }
            catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
            {
                // One log that may not be read must not cost what the other jobs wrote.
                return new FailedJob(job.Name, string.Empty, $"Its log could not be read: {exception.Message}") { Reason = job.Reason };
            }
        })).ConfigureAwait(false);
    }

    /// <summary>
    /// Collects the jobs of a pipeline that failed, and those of the pipelines it started: a pipeline
    /// that is put together from child pipelines fails in one of them, and has no failed job itself.
    /// </summary>
    /// <param name="startedBy">The jobs that led from the pipeline that is shown to this one, as the start of a name; empty for that pipeline itself.</param>
    private async Task FindFailedJobsAsync(
        string projectId,
        string pipelineId,
        string startedBy,
        int depth,
        List<FoundJob> found,
        CancellationToken cancellationToken)
    {
        var pipelineUrl = $"projects/{Uri.EscapeDataString(projectId)}/pipelines/{pipelineId}";
        using var jobs = await _api.GetAsync($"{pipelineUrl}/jobs?scope[]=failed&per_page=20", cancellationToken).ConfigureAwait(false);
        found.AddRange(jobs.RootElement.Items().Select(job => new FoundJob(Id(job), projectId, startedBy + Name(job), Note: null)
        {
            // "script_failure", "runner_system_failure", "stuck_or_timeout_failure": said in words.
            Reason = job.GetText("failure_reason") is { Length: > 0 } reason ? reason.Replace('_', ' ') : null,
        }));

        using var bridges = await FindBridgesAsync($"{pipelineUrl}/bridges?scope[]=failed&per_page=20", cancellationToken).ConfigureAwait(false);
        foreach (var bridge in (bridges?.RootElement.Items() ?? []).OrderBy(Id).Take(FailedJobsRead))
        {
            var name = startedBy + Name(bridge);
            var downstream = bridge.GetObject("downstream_pipeline");
            var downstreamId = downstream.GetText("id");
            var downstreamProject = downstream.GetText("project_id");
            if (downstreamId.Length == 0 || downstreamProject.Length == 0)
            {
                var reason = bridge.GetText("failure_reason");
                found.Add(new FoundJob(Id(bridge), projectId, name, reason.Length == 0
                    ? "It was to start another pipeline and started none."
                    : $"It was to start another pipeline and started none: {reason.Replace('_', ' ')}."));
                continue;
            }

            if (depth + 1 >= MaxPipelineDepth)
            {
                found.Add(new FoundJob(Id(bridge), projectId, name, $"The pipeline it started failed; Meerkat does not follow pipelines that deep. See {downstream.GetText("web_url")}"));
                continue;
            }

            var before = found.Count;
            try
            {
                await FindFailedJobsAsync(downstreamProject, downstreamId, $"{name} › ", depth + 1, found, cancellationToken).ConfigureAwait(false);
            }
            catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
            {
                // The pipeline may run in a project the token does not reach. What the others say is still worth reading.
                found.Add(new FoundJob(Id(bridge), projectId, name, $"The pipeline it started could not be read: {exception.Message}"));
                continue;
            }

            if (found.Count == before)
            {
                found.Add(new FoundJob(Id(bridge), projectId, name, "The pipeline it started failed, and GitLab names no job of it that failed."));
            }
        }
    }

    /// <summary>The bridges of a pipeline; none where the server does not tell, as one before GitLab 12.3 does not.</summary>
    private async Task<JsonDocument?> FindBridgesAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            return await _api.GetAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
        {
            return null;
        }
    }

    private static long Id(JsonElement job) => long.TryParse(job.GetText("id"), out var id) ? id : 0;

    private static string Name(JsonElement job) => $"{job.GetText("stage")} · {job.GetText("name")}";

    /// <param name="Note">What to say instead of a log; null for a job whose log is to be read.</param>
    private sealed record FoundJob(long Id, string ProjectId, string Name, string? Note)
    {
        public string? Reason { get; init; }
    }

    public async Task<IReadOnlyList<ChangeRequest>> ListReviewRequestsAsync(CancellationToken cancellationToken)
    {
        var userName = Uri.EscapeDataString(await GetUserNameAsync(cancellationToken).ConfigureAwait(false));
        return await ListMergeRequestsAsync(
            $"merge_requests?scope=all&state=opened&reviewer_username={userName}&per_page=20",
            cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<ChangeRequest>> ListMyChangeRequestsAsync(CancellationToken cancellationToken) =>
        ListMergeRequestsAsync("merge_requests?scope=created_by_me&state=opened&per_page=20", cancellationToken);

    public Task RetryAsync(PipelineRun run, CancellationToken cancellationToken) =>
        _api.PostAsync($"projects/{Uri.EscapeDataString(run.Project.Id)}/pipelines/{run.Id}/retry", cancellationToken);

    public void Dispose()
    {
        client.Dispose();
        downloads?.Dispose();
    }

    private async Task<IReadOnlyList<PipelineSchedule>> ListSchedulesAsync(GitProject project, CancellationToken cancellationToken)
    {
        var projectUrl = $"projects/{Uri.EscapeDataString(project.Id)}";
        using var schedules = await _api
            .GetAsync($"{projectUrl}/pipeline_schedules?per_page={SchedulesPerProject}", cancellationToken)
            .ConfigureAwait(false);
        var items = schedules.RootElement.Items().ToList();
        if (items.Count == 0)
        {
            return [];
        }

        // Only the details of a schedule name its last pipeline, and then without its times. The
        // scheduled pipelines of the project have those, and one request covers most schedules.
        using var recent = await _api
            .GetAsync($"{projectUrl}/pipelines?source=schedule&per_page={PipelinesPerProject}&order_by=updated_at", cancellationToken)
            .ConfigureAwait(false);
        var recentRuns = recent.RootElement.Items()
            .Select(pipeline => ToRun(project, pipeline))
            .GroupBy(run => run.Id)
            .ToDictionary(group => group.Key, group => group.First());

        var schedulesPage = new Uri(serverUrl, $"/{project.Name}/-/pipeline_schedules").AbsoluteUri;
        return await Task.WhenAll(items.Select(async schedule =>
        {
            var id = schedule.GetText("id");
            using var details = await _api.GetAsync($"{projectUrl}/pipeline_schedules/{id}", cancellationToken).ConfigureAwait(false);
            var lastRunId = details.RootElement.GetObject("last_pipeline").GetText("id");

            PipelineRun? lastRun = null;
            if (lastRunId.Length > 0 && !recentRuns.TryGetValue(lastRunId, out lastRun))
            {
                using var pipeline = await _api.GetAsync($"{projectUrl}/pipelines/{lastRunId}", cancellationToken).ConfigureAwait(false);
                lastRun = ToRun(project, pipeline.RootElement);
            }

            var isActive = schedule.GetObject("active").ValueKind != JsonValueKind.False;
            return new PipelineSchedule(
                project,
                id,
                schedule.GetText("description"),
                schedule.GetText("ref"),
                isActive,
                isActive ? schedule.GetTime("next_run_at") : null,
                lastRun,
                schedulesPage);
        })).ConfigureAwait(false);
    }

    // GitLab has one set of jobs per project. Pipelines count as the same thing where they were started the same
    // way, so that a scheduled or manual run does not stand for the one of a pushed tag.
    private LatestRun ToLatestRun(PipelineRun run, string source) => new(
        run,
        run.Project.Id,
        source,
        _defaultBranches.ContainsKey((run.Project.Id, run.Ref)) ? null : token => AskAboutRefAsync(run, token));

    /// <summary>
    /// What became of the branch, tag or merge request a pipeline ran for. Where the question cannot be
    /// answered it counts as open: a failure is not to be hidden on a guess.
    /// </summary>
    private async Task<RefAnswer> AskAboutRefAsync(PipelineRun run, CancellationToken cancellationToken)
    {
        var projectUrl = $"projects/{Uri.EscapeDataString(run.Project.Id)}";
        try
        {
            // "refs/merge-requests/12/head" is neither branch nor tag, and stays after the merge.
            if (run.Ref.StartsWith(MergeRequestRefs, StringComparison.Ordinal))
            {
                var number = Uri.EscapeDataString(run.Ref[MergeRequestRefs.Length..].Split('/')[0]);
                using var mergeRequest = await _api
                    .FindAsync($"{projectUrl}/merge_requests/{number}", cancellationToken)
                    .ConfigureAwait(false);
                return mergeRequest?.RootElement.GetText("state") switch
                {
                    "merged" => new(RefState.Merged, IsLasting: true),
                    null => new(RefState.Gone, IsLasting: true),

                    // A closed merge request may be opened again, so that answer is not kept for good.
                    "closed" => new(RefState.Gone),
                    _ => new(RefState.Open),
                };
            }

            var name = Uri.EscapeDataString(run.Ref);
            using var branch = await _api.FindAsync($"{projectUrl}/repository/branches/{name}", cancellationToken).ConfigureAwait(false);
            if (branch is not null)
            {
                if (branch.RootElement.GetObject("default").ValueKind == JsonValueKind.True)
                {
                    _defaultBranches[(run.Project.Id, run.Ref)] = true;
                    return new(RefState.Open);
                }

                return branch.RootElement.GetObject("merged").ValueKind == JsonValueKind.True
                    ? new(RefState.Merged, IsLasting: true)
                    : new(RefState.Open);
            }

            using var tag = await _api.FindAsync($"{projectUrl}/repository/tags/{name}", cancellationToken).ConfigureAwait(false);
            return tag is not null ? new(RefState.Tag) : new(RefState.Gone, IsLasting: true);
        }
        catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
        {
            return new(RefState.Open);
        }
    }

    /// <summary>The names of the newest tags of a project; none where it does not tell.</summary>
    private async Task<IReadOnlySet<string>> ListTagsAsync(GitProject project, CancellationToken cancellationToken)
    {
        try
        {
            using var tags = await _api
                .FindAsync(
                    $"projects/{Uri.EscapeDataString(project.Id)}/repository/tags?order_by=updated&sort=desc&per_page=100",
                    cancellationToken)
                .ConfigureAwait(false);
            return (tags?.RootElement.Items() ?? []).Select(tag => tag.GetText("name")).ToHashSet(StringComparer.Ordinal);
        }
        catch (GitProviderException exception) when (exception.Kind == GitFailureKind.Other)
        {
            return new HashSet<string>();
        }
    }

    private async Task<IReadOnlyList<ChangeRequest>> ListMergeRequestsAsync(string url, CancellationToken cancellationToken)
    {
        using var mergeRequests = await _api.GetAsync(url, cancellationToken).ConfigureAwait(false);
        return [.. mergeRequests.RootElement.Items().Select(ToChangeRequest)];
    }

    private static PipelineRun ToRun(GitProject project, JsonElement pipeline)
    {
        var updatedAt = pipeline.GetTime("updated_at") ?? DateTimeOffset.MinValue;
        return new PipelineRun(
            project,
            pipeline.GetText("id"),
            $"#{pipeline.GetText("id")}",
            pipeline.GetText("ref"),
            WorkflowName: null,
            ToStatus(pipeline.GetText("status")),
            updatedAt,
            pipeline.GetTime("started_at") ?? pipeline.GetTime("created_at"),
            pipeline.GetText("web_url"));
    }

    private static PipelineStage ToStage(string name, IReadOnlyList<JsonElement> jobs)
    {
        var statuses = jobs.Select(job => ToStatus(job.GetText("status"))).ToList();
        var failedJob = jobs.FirstOrDefault(job => ToStatus(job.GetText("status")) == PipelineStatus.Failed);

        var status = statuses switch
        {
            _ when statuses.Contains(PipelineStatus.Failed) => PipelineStatus.Failed,
            _ when statuses.Contains(PipelineStatus.Running) => PipelineStatus.Running,
            _ when statuses.Contains(PipelineStatus.Waiting) => PipelineStatus.Waiting,
            _ when statuses.Contains(PipelineStatus.Success) => PipelineStatus.Success,
            _ => PipelineStatus.Canceled,
        };

        // What a bridge wrote is the pipeline it started, so that is where its failure is read.
        var startedUrl = failedJob.GetObject("downstream_pipeline").GetText("web_url");
        return new PipelineStage(name, status, status == PipelineStatus.Failed ? startedUrl.Length > 0 ? startedUrl : failedJob.GetText("web_url") : null);
    }

    private static ChangeRequest ToChangeRequest(JsonElement mergeRequest)
    {
        // "group/project!12" identifies the merge request across projects.
        var fullReference = mergeRequest.GetObject("references").GetText("full");
        var separator = fullReference.LastIndexOf('!');
        return new ChangeRequest(
            separator > 0 ? fullReference[..separator] : string.Empty,
            $"!{mergeRequest.GetText("iid")}",
            mergeRequest.GetText("title"),
            mergeRequest.GetObject("author").GetText("name"),
            mergeRequest.GetTime("updated_at") ?? DateTimeOffset.MinValue,
            mergeRequest.GetText("web_url"));
    }

    private static PipelineStatus ToStatus(string status) => status switch
    {
        "success" => PipelineStatus.Success,
        "failed" => PipelineStatus.Failed,
        "running" => PipelineStatus.Running,
        "pending" or "waiting_for_resource" or "preparing" or "scheduled" or "manual" => PipelineStatus.Waiting,
        _ => PipelineStatus.Canceled,
    };
}

using System.Net;
using System.Net.Http;
using System.Text.Json;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Tests.Git;

/// <summary>Which of the runs of a project are listed: the list is short, but no failure falls off it.</summary>
public class GitListedRunsTests
{
    private const string GitLabApi = "https://gitlab.example.com/api/v4/";
    private const string GitHubApi = "https://api.github.com/";

    private static readonly DateTimeOffset Noon = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly GitProject Core = new("7", "shop/shop-core");
    private static readonly GitProject Shop = new("acme/shop", "acme/shop");

    private readonly FakeHttpHandler _http = new();

    [Fact]
    public async Task GitLab_WithoutFailures_ShowsTheNewestThreeBranchesOfAProject()
    {
        Pipelines("7", (5, "a", "success", 1), (4, "b", "success", 2), (3, "c", "running", 3), (2, "d", "success", 4), (1, "a", "failed", 5));
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // The old failure of "a" is not the latest run of that branch any more.
        Assert.Equal(["5", "4", "3"], runs.Select(run => run.Id));
        Assert.Single(_http.Requests);
        Assert.Contains("per_page=100", _http.Requests[0]);
    }

    [Fact]
    public async Task GitLab_ListsAFailedBranchThatWouldBeCutOff()
    {
        Pipelines("7", (5, "a", "success", 1), (4, "b", "success", 2), (3, "c", "success", 3), (2, "d", "success", 4), (1, "release/4.2", "failed", 600));
        Exists("/api/v4/projects/7/repository/branches/release/4.2");
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // It takes the place of a green run while there is one to give up.
        Assert.Equal(["5", "4", "1"], runs.Select(run => run.Id));
        Assert.Equal(PipelineStatus.Failed, runs[^1].Status);
    }

    [Fact]
    public async Task GitLab_ListsEveryFailureHoweverManyThereAre()
    {
        var failed = Enumerable.Range(1, 12).Select(id => (id, $"feature-{id:00}", "failed", id)).ToArray();
        Pipelines("7", [.. failed, (13, "main", "success", 100)]);
        foreach (var (_, branch, _, _) in failed)
        {
            Exists($"/api/v4/projects/7/repository/branches/{branch}");
        }

        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // The newest run of the project is among them; the green one has no room left.
        Assert.Equal(Enumerable.Range(1, 12).Select(id => $"{id}"), runs.Select(run => run.Id));
    }

    [Fact]
    public async Task GitLab_ShowsTheNewestRunOfEveryProjectAndFillsUpWithTheNewestOfTheRest()
    {
        var projects = Enumerable.Range(1, 10).Select(id => new GitProject($"{id}", $"shop/part-{id}")).ToList();
        foreach (var project in projects)
        {
            var id = int.Parse(project.Id);
            Pipelines(project.Id, (id * 10, "main", "success", id * 60), (id * 10 + 1, "next", "success", id * 60 + 1));
        }

        using var provider = GitLab();

        var crowded = await provider.ListPipelinesAsync(projects, onlyMine: false, CancellationToken.None);
        var roomy = await provider.ListPipelinesAsync(projects.Take(6).ToList(), onlyMine: false, CancellationToken.None);

        // Ten projects need ten rows; six leave room for the two newest of the other runs.
        Assert.Equal(projects, crowded.Select(run => run.Project));
        Assert.All(crowded, run => Assert.Equal("main", run.Ref));
        Assert.Equal(["10", "11", "20", "21", "30", "40", "50", "60"], roomy.Select(run => run.Id));
    }

    [Fact]
    public async Task GitLab_LeavesOutOldFailuresOfRefsThatAreGone()
    {
        Pipelines(
            "7",
            (20, "main", "success", 1),
            (19, "a", "success", 2),
            (18, "b", "success", 3),
            (17, "deleted", "failed", 10),
            (16, "kept", "failed", 11),
            (15, "v1.4", "failed", 12),
            (14, "refs/merge-requests/3/head", "failed", 13),
            (13, "refs/merge-requests/4/merge", "failed", 14),
            (12, "refs/merge-requests/5/head", "failed", 15));
        Exists("/api/v4/projects/7/repository/branches/kept");
        Exists("/api/v4/projects/7/repository/tags/v1.4");
        _http.Respond("/api/v4/projects/7/merge_requests/3", """{"iid":3,"state":"opened"}""")
            .Respond("/api/v4/projects/7/merge_requests/4", """{"iid":4,"state":"merged"}""")
            .Respond("/api/v4/projects/7/merge_requests/5", """{"iid":5,"state":"closed"}""");
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // Kept branch, tag and open merge request; the failures took the places of the older green runs.
        Assert.Equal(["20", "16", "15", "14"], runs.Select(run => run.Id));

        // What is gone for good is not asked about again; a closed merge request may be opened again.
        _http.Requests.Clear();
        await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.DoesNotContain(_http.Requests, request => request.Contains("deleted") || request.EndsWith("merge_requests/4"));
        Assert.Contains(_http.Requests, request => request.EndsWith("merge_requests/5"));
        Assert.Contains(_http.Requests, request => request.EndsWith("branches/kept"));
    }

    [Fact]
    public async Task GitLab_KeepsARecentFailureOfADeletedBranchAndAsksAboutItOnce()
    {
        Pipelines("7", (5, "just-deleted", "failed", 1), (4, "main", "success", 2));
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);
        _http.Requests.Clear();
        var again = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.Equal(["5", "4"], runs.Select(run => run.Id));
        Assert.Equal(["5", "4"], again.Select(run => run.Id));
        Assert.All(again, run => Assert.False(run.IsMerged));
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task GitLab_LeavesOutAnOldFailureOfAMergedBranch()
    {
        Pipelines("7", (5, "a", "success", 1), (4, "b", "success", 2), (3, "c", "success", 3), (2, "fix/import", "failed", 4), (1, "open", "failed", 5));
        Branch("fix/import", merged: true);
        Branch("open", merged: false);
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // The open branch keeps its failure; the merged one gives its place to a newer run.
        Assert.Equal(["5", "4", "1"], runs.Select(run => run.Id));
        Assert.All(runs, run => Assert.False(run.IsMerged));

        // Merged is remembered, open is asked about again, as it may be merged at any time.
        _http.Requests.Clear();
        await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.DoesNotContain(_http.Requests, request => request.Contains("fix/import"));
        Assert.Contains(_http.Requests, request => request.EndsWith("branches/open"));
    }

    [Fact]
    public async Task GitLab_MarksARecentFailureOfAMergedBranchOrMergeRequest()
    {
        Pipelines("7", (5, "refs/merge-requests/3/head", "failed", 1), (4, "fix", "failed", 2), (3, "open", "failed", 3), (2, "main", "success", 4));
        _http.Respond("/api/v4/projects/7/merge_requests/3", """{"iid":3,"state":"merged"}""");
        Branch("fix", merged: true);
        Branch("open", merged: false);
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // The three newest are listed as they would be anyway, the merged ones marked as such.
        Assert.Equal(["5", "4", "3"], runs.Select(run => run.Id));
        Assert.Equal([true, true, false], runs.Select(run => run.IsMerged));
    }

    [Fact]
    public async Task GitLab_NeverTakesTheDefaultBranchForMergedAndAsksWhichItIsOnce()
    {
        Pipelines("7", (5, "main", "failed", 1));
        _http.Respond("/api/v4/projects/7/repository/branches/main", """{"name":"main","default":true,"merged":false}""");
        using var provider = GitLab();

        var run = Assert.Single(await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None));
        await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.False(run.IsMerged);
        Assert.Single(_http.Requests, request => request.EndsWith("branches/main"));
    }

    [Fact]
    public async Task GitLab_KeepsAFailureWhenItMayNotAskForItsBranch()
    {
        Pipelines("7", (5, "a", "success", 1), (4, "b", "success", 2), (3, "c", "success", 3), (2, "private", "failed", 4));
        _http.Respond("/api/v4/projects/7/repository/branches/private", """{"message":"403 Forbidden"}""", HttpStatusCode.Forbidden);
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.Contains(runs, run => run.Ref == "private");
    }

    [Fact]
    public async Task GitLab_DoesNotHideARejectedTokenBehindTheQuestionForABranch()
    {
        Pipelines("7", (5, "a", "success", 1), (4, "b", "success", 2), (3, "c", "success", 3), (2, "d", "failed", 4));
        _http.Respond("/api/v4/projects/7/repository/branches/d", """{"message":"401 Unauthorized"}""", HttpStatusCode.Unauthorized);
        using var provider = GitLab();

        var exception = await Assert.ThrowsAsync<GitProviderException>(
            () => provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None));

        Assert.Equal(GitFailureKind.Unauthorized, exception.Kind);
    }

    [Fact]
    public async Task GitLab_AsksForABranchByItsEscapedName()
    {
        var sent = new List<string>();
        Pipelines("7", (5, "a", "success", 1), (4, "b", "success", 2), (3, "c", "success", 3), (2, "fix/a#1", "failed", 4));
        using var recorder = new PathRecorder(sent, _http);
        using var provider = new GitLabProvider(
            new HttpClient(recorder) { BaseAddress = new Uri(GitLabApi) },
            new Uri("https://gitlab.example.com"));

        await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.Contains("/api/v4/projects/7/repository/branches/fix%2Fa%231", sent);
        Assert.Contains("/api/v4/projects/7/repository/tags/fix%2Fa%231", sent);
    }

    [Fact]
    public async Task GitHub_ListsFailuresBeyondTheLimitWhileTheirRefExists()
    {
        _http.Respond("/repos/acme/shop/actions/runs?", Runs(
            (9, "main", "success", "acme/shop", 1),
            (8, "a", "success", "acme/shop", 2),
            (7, "b", "success", "acme/shop", 3),
            (6, "release/4.2", "failure", "acme/shop", 4),
            (5, "deleted", "failure", "acme/shop", 5),
            (4, "v1.4", "failure", "acme/shop", 6),
            (3, "from-a-fork", "failure", "robin/shop", 7)));
        Exists("/repos/acme/shop/branches/release/4.2");
        Exists("/repos/acme/shop/git/ref/tags/v1.4");
        Exists("/repos/robin/shop/branches/from-a-fork");
        using var provider = new GitHubProvider(_http.CreateClient(GitHubApi), new Uri("https://github.com"));

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        Assert.Equal(["9", "6", "4", "3"], runs.Select(run => run.Id));
        Assert.Contains("per_page=100", _http.Requests[0]);

        _http.Requests.Clear();
        await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        Assert.DoesNotContain(_http.Requests, request => request.Contains("deleted"));
    }

    [Fact]
    public async Task GitHub_TakesABranchThatIsOnlyBehindTheDefaultBranchForMerged()
    {
        _http.Respond("/repos/acme/shop/actions/runs?", Runs(
            (9, "main", "failure", "acme/shop", 1),
            (8, "a", "success", "acme/shop", 2),
            (7, "b", "success", "acme/shop", 3),
            (6, "fix/import", "failure", "acme/shop", 4),
            (5, "open", "failure", "acme/shop", 5),
            (4, "even", "failure", "acme/shop", 6),
            (3, "from-a-fork", "failure", "robin/shop", 7)));
        _http.Respond("/repos/acme/shop", """{"default_branch":"main"}""");
        foreach (var branch in new[] { "fix/import", "open", "even" })
        {
            Exists($"/repos/acme/shop/branches/{branch}");
        }

        Exists("/repos/robin/shop/branches/from-a-fork");
        Compared("fix/import", "behind");
        Compared("open", "diverged");
        Compared("even", "identical");
        Compared("robin:from-a-fork", "behind");
        using var provider = new GitHubProvider(_http.CreateClient(GitHubApi), new Uri("https://github.com"));

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        // The default branch, the open one and one that is no different yet stay; the merged ones are left out.
        Assert.Equal(["9", "5", "4"], runs.Select(run => run.Id));
        Assert.All(runs, run => Assert.False(run.IsMerged));
        Assert.DoesNotContain(_http.Requests, request => request.Contains("compare/main...main"));

        _http.Requests.Clear();
        await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        Assert.DoesNotContain(_http.Requests, request => request.Contains("fix/import") || request.Contains("from-a-fork"));
        Assert.DoesNotContain(_http.Requests, request => request == "GET /repos/acme/shop");
    }

    private static string Runs(params (int Id, string Branch, string Conclusion, string Repository, int MinutesAgo)[] runs) =>
        JsonSerializer.Serialize(new
        {
            workflow_runs = runs.Select(run => new
            {
                id = run.Id,
                run_number = run.Id,
                name = "CI",
                head_branch = run.Branch,
                head_repository = new { full_name = run.Repository },
                status = "completed",
                conclusion = run.Conclusion,
                updated_at = Noon.AddMinutes(-run.MinutesAgo),
                html_url = $"https://github.com/acme/shop/actions/runs/{run.Id}",
            }),
        });

    private GitLabProvider GitLab() => new(_http.CreateClient(GitLabApi), new Uri("https://gitlab.example.com"));

    private void Pipelines(string projectId, params (int Id, string Ref, string Status, int MinutesAgo)[] pipelines) =>
        _http.Respond($"/api/v4/projects/{projectId}/pipelines?", JsonSerializer.Serialize(pipelines.Select(pipeline => new
        {
            id = pipeline.Id,
            @ref = pipeline.Ref,
            status = pipeline.Status,
            updated_at = Noon.AddMinutes(-pipeline.MinutesAgo),
            web_url = $"https://gitlab.example.com/p/{pipeline.Id}",
        })));

    private void Exists(string path) => _http.Respond(path, "{}");

    private void Branch(string name, bool merged) =>
        _http.Respond($"/api/v4/projects/7/repository/branches/{name}", JsonSerializer.Serialize(new { name, merged, @default = false }));

    private void Compared(string head, string status) =>
        _http.Respond($"/repos/acme/shop/compare/main...{head}", JsonSerializer.Serialize(new { status }));

    /// <summary>Keeps the paths as they went out, still escaped.</summary>
    private sealed class PathRecorder(List<string> paths, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (paths)
            {
                paths.Add(request.RequestUri!.AbsolutePath);
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}

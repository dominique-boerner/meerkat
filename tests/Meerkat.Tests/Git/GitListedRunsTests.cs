using System.Net;
using System.Net.Http;
using System.Text.Json;
using Meerkat.Tests.Notes;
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
    private readonly ManualTimeProvider _clock = new(Noon.UtcDateTime);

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
        LetTimePass();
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
        LetTimePass();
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

        // Merged is remembered, open is asked about again after a while, as it may be merged at any time.
        LetTimePass();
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
        LetTimePass();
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
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        Assert.Equal(["9", "6", "4", "3"], runs.Select(run => run.Id));
        Assert.Contains("per_page=100", _http.Requests[0]);

        LetTimePass();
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
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        // The default branch, the open one and one that is no different yet stay; the merged ones are left out.
        Assert.Equal(["9", "5", "4"], runs.Select(run => run.Id));
        Assert.All(runs, run => Assert.False(run.IsMerged));
        Assert.DoesNotContain(_http.Requests, request => request.Contains("compare/main...main"));

        LetTimePass();
        _http.Requests.Clear();
        await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        Assert.DoesNotContain(_http.Requests, request => request.Contains("fix/import") || request.Contains("from-a-fork"));
        Assert.DoesNotContain(_http.Requests, request => request == "GET /repos/acme/shop");
    }

    [Fact]
    public async Task GitLab_AsksAboutAnOpenBranchAgainOnlyAfterAWhile()
    {
        Pipelines("7", (5, "a", "failed", 1), (4, "main", "success", 2));
        Branch("a", merged: false);
        using var provider = GitLab();

        await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);
        _http.Requests.Clear();
        LetTimePass(minutes: 4);
        var soon = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // The failure is still listed, and nothing but the list was asked for.
        Assert.Contains(soon, run => run.Ref == "a");
        Assert.Single(_http.Requests);

        _http.Requests.Clear();
        LetTimePass(minutes: 1);
        await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.Single(_http.Requests, request => request.EndsWith("branches/a"));
    }

    [Fact]
    public async Task GitHub_AsksOncePerBranchWhateverTheNumberOfWorkflows()
    {
        _http.Respond("/repos/acme/shop/actions/runs?", Workflows(
            (9, "main", "success", "CI"),
            (8, "feature", "failure", "CI"),
            (7, "feature", "failure", "Lint"),
            (6, "feature", "failure", "Docs")));
        _http.Respond("/repos/acme/shop", """{"default_branch":"main"}""");
        Exists("/repos/acme/shop/branches/feature");
        Compared("feature", "diverged");
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        Assert.Equal(["9", "8", "7", "6"], runs.Select(run => run.Id));
        Assert.Single(_http.Requests, request => request.EndsWith("branches/feature"));
        Assert.Single(_http.Requests, request => request.Contains("compare/main...feature"));
    }

    [Fact]
    public async Task GitLab_AsksAboutAFewBranchesPerRefreshAndComesToAllOfThem()
    {
        var failed = Enumerable.Range(1, 25).Select(id => (id, $"feature-{id:00}", "failed", id)).ToArray();
        Pipelines("7", [.. failed, (26, "main", "success", 100)]);
        foreach (var (_, branch, _, _) in failed)
        {
            Branch(branch, merged: false);
        }

        using var provider = GitLab();
        var asked = new List<string>();
        for (var refresh = 0; refresh < 3; refresh++)
        {
            _http.Requests.Clear();
            var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

            // Those not asked about yet are listed all the same.
            Assert.Equal(25, runs.Count(run => run.Status == PipelineStatus.Failed));
            Assert.True(_http.Requests.Count(request => request.Contains("/branches/")) <= 10);
            asked.AddRange(_http.Requests.Where(request => request.Contains("/branches/")));
        }

        Assert.Equal(25, asked.Distinct().Count());
        Assert.Equal(25, asked.Count);
    }

    [Fact]
    public async Task GitLab_SendsOnlyAFewRequestsAtATime()
    {
        var failed = Enumerable.Range(1, 10).Select(id => (id, $"feature-{id:00}", "failed", id)).ToArray();
        Pipelines("7", failed);
        foreach (var (id, branch, _, _) in failed)
        {
            Branch(branch, merged: false);
            _http.Respond($"/api/v4/projects/7/pipelines/{id}/jobs", "[]");
        }

        using var gate = new SlowAnswers(_http);
        using var provider = new GitLabProvider(
            new HttpClient(gate) { BaseAddress = new Uri(GitLabApi) },
            new Uri("https://gitlab.example.com"));

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);
        await Task.WhenAll(runs.Select(run => provider.GetStagesAsync(run, CancellationToken.None)));

        Assert.Equal(10, runs.Count);
        Assert.InRange(gate.MostAtOnce, 2, 4);
    }

    [Fact]
    public async Task GitLab_ReadsTheStagesOfAFailedRunOnceUntilItChanges()
    {
        _http.Respond("/api/v4/projects/7/pipelines/5/jobs", """[{"id":1,"stage":"test","name":"unit","status":"failed"}]""");
        var run = new PipelineRun(Core, "5", "#5", "a", null, PipelineStatus.Failed, Noon, null, "https://gitlab.example.com/p/5");
        using var provider = GitLab();

        await provider.GetStagesAsync(run, CancellationToken.None);
        var again = await provider.GetStagesAsync(run, CancellationToken.None);

        Assert.Equal("test", Assert.Single(again).Name);

        // One request for the jobs and one for those that start other pipelines.
        Assert.Equal(2, _http.Requests.Count);

        // Run again and failed again.
        await provider.GetStagesAsync(run with { UpdatedAt = Noon.AddMinutes(1) }, CancellationToken.None);

        Assert.Equal(4, _http.Requests.Count);
    }

    [Fact]
    public async Task GitLab_AFailedTagIsSupersededOnceANewerTagSucceeded()
    {
        Pipelines(
            "7",
            (30, "main", "success", 1),
            (29, "v1.17.0", "success", 2),
            (28, "a", "success", 3),
            (20, "v1.15.0", "failed", 600));
        Exists("/api/v4/projects/7/repository/tags/v1.15.0");
        _http.Respond("/api/v4/projects/7/repository/tags?", """[{"name":"v1.17.0"},{"name":"v1.15.0"}]""");
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        // Old and made good: it gives its place to the release that succeeded.
        Assert.Equal(["30", "29", "28"], runs.Select(run => run.Id));

        // And that stays so without asking again.
        LetTimePass();
        _http.Requests.Clear();
        await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task GitLab_MarksARecentSupersededTag()
    {
        Pipelines("7", (30, "v2.1", "success", 1), (29, "v2.0", "failed", 2));
        Exists("/api/v4/projects/7/repository/tags/v2.0");
        _http.Respond("/api/v4/projects/7/repository/tags?", """[{"name":"v2.1"},{"name":"v2.0"}]""");
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        var superseded = runs.Single(run => run.Ref == "v2.0");
        Assert.True(superseded.IsSuperseded);
        Assert.False(superseded.IsMerged);
        Assert.Equal(PipelineStatus.Failed, superseded.Status);
    }

    [Theory]
    [InlineData(30, "next", "success", "push")] // A branch that succeeded later is no newer tag.
    [InlineData(10, "v1.4", "success", "push")] // A tag that was run before the failure is not newer.
    [InlineData(30, "v1.6", "failed", "push")] // Neither is a later tag that failed
    [InlineData(30, "v1.6", "running", "push")] // or still runs.
    [InlineData(30, "v1.6", "success", "schedule")] // A scheduled run does not stand for that of a pushed tag.
    public async Task GitLab_KeepsAFailedTagThatNothingMadeGood(int id, string other, string status, string source)
    {
        _http.Respond("/api/v4/projects/7/pipelines?", JsonSerializer.Serialize(new[]
        {
            new { id, @ref = other, status, source, updated_at = Noon.AddMinutes(-1), web_url = "https://gitlab.example.com/p/1" },
            new { id = 20, @ref = "v1.5", status = "failed", source = "push", updated_at = Noon.AddMinutes(-2), web_url = "https://gitlab.example.com/p/2" },
        }));
        Exists("/api/v4/projects/7/repository/tags/v1.5");
        Exists($"/api/v4/projects/7/repository/tags/{(other == "next" ? "none" : other)}");
        _http.Respond("/api/v4/projects/7/repository/tags?", """[{"name":"v1.6"},{"name":"v1.5"},{"name":"v1.4"}]""");
        Branch("next", merged: false);
        using var provider = GitLab();

        var runs = await provider.ListPipelinesAsync([Core], onlyMine: false, CancellationToken.None);

        var kept = runs.Single(run => run.Ref == "v1.5");
        Assert.False(kept.IsSettled);
    }

    [Fact]
    public async Task GitHub_AFailedTagIsSupersededByTheSameWorkflowOnANewerTagOnly()
    {
        _http.Respond("/repos/acme/shop/actions/runs?", Workflows(
            (40, "main", "success", "Release"),
            (39, "v1.17.0", "success", "Release"),
            (38, "v1.16.0", "success", "CI"),
            (30, "v1.15.0", "failure", "Release"),
            (29, "v1.14.0", "failure", "Docs")));
        _http.Respond("/repos/acme/shop", """{"default_branch":"main"}""");
        Tag("v1.15.0");
        Tag("v1.14.0");
        _http.Respond(
            "/repos/acme/shop/git/matching-refs/tags/",
            """[{"ref":"refs/tags/v1.14.0"},{"ref":"refs/tags/v1.15.0"},{"ref":"refs/tags/v1.16.0"},{"ref":"refs/tags/v1.17.0"}]""");
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        // "Release" succeeded on a newer tag; "Docs" did not, whatever the other workflows did.
        Assert.DoesNotContain(runs, run => run.Ref == "v1.15.0");
        Assert.False(runs.Single(run => run.Ref == "v1.14.0").IsSettled);
        Assert.Single(_http.Requests, request => request.Contains("matching-refs"));
    }

    [Fact]
    public async Task GitHub_KeepsAFailedTagWhereOnlyABranchSucceededLater()
    {
        _http.Respond("/repos/acme/shop/actions/runs?", Workflows(
            (40, "main", "success", "Release"),
            (30, "v1.15.0", "failure", "Release")));
        _http.Respond("/repos/acme/shop", """{"default_branch":"main"}""");
        Tag("v1.15.0");
        _http.Respond("/repos/acme/shop/git/matching-refs/tags/", """[{"ref":"refs/tags/v1.15.0"}]""");
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        Assert.False(runs.Single(run => run.Ref == "v1.15.0").IsSettled);
    }

    [Fact]
    public async Task GitHub_LeavesOutAFailureOfMineOnceALaterRunOfSomeoneElseTookItsPlace()
    {
        MyRuns((9, "main", "success"), (8, "feature", "failure"));
        RunsOfEveryone("feature", (12, "acme/shop"), (8, "acme/shop"));
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);

        // GitHub lists what "dev" started only, and so not the run 12 that came after the failure.
        Assert.Equal(["9"], runs.Select(run => run.Id));

        // What was overtaken stays so, and is not asked about again.
        LetTimePass();
        _http.Requests.Clear();
        var again = await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);

        Assert.Equal(["9"], again.Select(run => run.Id));
        Assert.DoesNotContain(_http.Requests, request => request.Contains("/workflows/"));
    }

    [Fact]
    public async Task GitHub_KeepsAFailureOfMineThatIsStillTheLatestRunAndAsksAgainOnlyAfterAWhile()
    {
        MyRuns((9, "main", "success"), (8, "feature", "failure"));
        RunsOfEveryone("feature", (8, "acme/shop"), (5, "acme/shop"));
        Exists("/repos/acme/shop/branches/feature");
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);
        _http.Requests.Clear();
        LetTimePass(minutes: 4);
        var soon = await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);

        Assert.Equal(["9", "8"], runs.Select(run => run.Id));
        Assert.Equal(["9", "8"], soon.Select(run => run.Id));
        Assert.DoesNotContain(_http.Requests, request => request.Contains("/workflows/"));

        // Someone may start a run on the branch at any time.
        LetTimePass(minutes: 1);
        await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);

        Assert.Single(_http.Requests, request => request.Contains("/workflows/7/runs?branch=feature"));
    }

    [Fact]
    public async Task GitHub_ARunOnABranchOfTheSameNameInAForkTakesNoPlace()
    {
        MyRuns((9, "main", "success"), (8, "patch-1", "failure"));
        RunsOfEveryone("patch-1", (12, "robin/shop"), (8, "acme/shop"));
        Exists("/repos/acme/shop/branches/patch-1");
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);

        Assert.Equal(["9", "8"], runs.Select(run => run.Id));
    }

    [Fact]
    public async Task GitHub_KeepsAFailureOfMineWhenItMayNotAskForTheRunsOfOthers()
    {
        MyRuns((9, "main", "success"), (8, "feature", "failure"));
        _http.Respond("/repos/acme/shop/actions/workflows/7/runs", """{"message":"Forbidden"}""", HttpStatusCode.Forbidden);
        Exists("/repos/acme/shop/branches/feature");
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);

        Assert.Equal(["9", "8"], runs.Select(run => run.Id));
        Assert.Contains(_http.Requests, request => request.Contains("/workflows/7/runs?branch=feature"));
    }

    [Fact]
    public async Task GitHub_AsksForTheRunsOfOthersOnlyWhereTheListLeavesThemOut()
    {
        _http.Respond("/repos/acme/shop/actions/runs?", OneWorkflow((9, "main", "success", "CI", "acme/shop"), (8, "feature", "failure", "CI", "acme/shop")));
        Exists("/repos/acme/shop/branches/feature");
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        // The list of everyone's runs would have named a later one itself.
        Assert.Equal(["9", "8"], runs.Select(run => run.Id));
        Assert.DoesNotContain(_http.Requests, request => request.Contains("/workflows/"));
    }

    [Fact]
    public async Task GitHub_AsksAboutAFewFailuresOfMinePerRefreshAndComesToAllOfThem()
    {
        var failed = Enumerable.Range(1, 25).Select(id => (id, $"feature-{id:00}", "failure")).ToArray();
        MyRuns([.. failed, (26, "main", "success")]);
        using var provider = GitHub();
        var asked = new List<string>();
        for (var refresh = 0; refresh < 3; refresh++)
        {
            _http.Requests.Clear();
            await provider.ListPipelinesAsync([Shop], onlyMine: true, CancellationToken.None);

            Assert.True(_http.Requests.Count(request => request.Contains("/workflows/")) <= 10);
            asked.AddRange(_http.Requests.Where(request => request.Contains("/workflows/")));
        }

        Assert.Equal(25, asked.Distinct().Count());
        Assert.Equal(25, asked.Count);
    }

    [Fact]
    public async Task GitHub_ARenamedWorkflowIsStillTheSameWorkflow()
    {
        _http.Respond("/repos/acme/shop/actions/runs?", OneWorkflow(
            (9, "main", "success", "Update GitHub Pages", "acme/shop"),
            (8, "main", "failure", "Pages", "acme/shop")));
        using var provider = GitHub();

        var runs = await provider.ListPipelinesAsync([Shop], onlyMine: false, CancellationToken.None);

        // The failure ran under the old name; the run under the new one took its place.
        Assert.Equal(["9"], runs.Select(run => run.Id));
    }

    /// <summary>What GitHub lists where it is asked for the runs "dev" started, all of them of the workflow 7.</summary>
    private void MyRuns(params (int Id, string Branch, string Conclusion)[] runs) =>
        _http.Respond("/user", """{"login":"dev"}""")
            .Respond("/repos/acme/shop/actions/runs?", OneWorkflow([.. runs.Select(run => (run.Id, run.Branch, run.Conclusion, "CI", "acme/shop"))]));

    /// <summary>What GitHub lists for the workflow 7 on the branches of one name, whoever started the runs.</summary>
    private void RunsOfEveryone(string branch, params (int Id, string Repository)[] runs) =>
        _http.Respond(
            $"/repos/acme/shop/actions/workflows/7/runs?branch={branch}",
            OneWorkflow([.. runs.Select(run => (run.Id, branch, "success", "CI", run.Repository))]));

    /// <summary>Runs of the workflow 7, which keeps its id whatever it is called.</summary>
    private static string OneWorkflow(params (int Id, string Branch, string Conclusion, string Name, string Repository)[] runs) =>
        JsonSerializer.Serialize(new
        {
            workflow_runs = runs.Select(run => new
            {
                id = run.Id,
                run_number = run.Id,
                workflow_id = 7,
                name = run.Name,
                head_branch = run.Branch,
                head_repository = new { full_name = run.Repository },
                status = "completed",
                conclusion = run.Conclusion,
                updated_at = Noon.AddMinutes(run.Id - 1000),
                html_url = $"https://github.com/acme/shop/actions/runs/{run.Id}",
            }),
        });

    private static string Workflows(params (int Id, string Branch, string Conclusion, string Name)[] runs) =>
        JsonSerializer.Serialize(new
        {
            workflow_runs = runs.Select(run => new
            {
                id = run.Id,
                run_number = run.Id,

                // Every workflow has an id of its own: the letters of the names used here add up differently.
                workflow_id = run.Name.Sum(letter => letter),
                name = run.Name,
                head_branch = run.Branch,
                head_repository = new { full_name = "acme/shop" },
                status = "completed",
                conclusion = run.Conclusion,
                updated_at = Noon.AddMinutes(run.Id - 1000),
                html_url = $"https://github.com/acme/shop/actions/runs/{run.Id}",
            }),
        });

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

    private GitLabProvider GitLab() =>
        new(_http.CreateClient(GitLabApi), new Uri("https://gitlab.example.com")) { TimeProvider = _clock };

    private GitHubProvider GitHub() =>
        new(_http.CreateClient(GitHubApi), new Uri("https://github.com")) { TimeProvider = _clock };

    /// <summary>By default long enough for what was found open to be asked about again.</summary>
    private void LetTimePass(int minutes = 5) => _clock.Now = _clock.Now.AddMinutes(minutes);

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

    /// <summary>A tag of GitHub: no branch of that name.</summary>
    private void Tag(string name)
    {
        _http.Respond($"/repos/acme/shop/branches/{name}", "{}", HttpStatusCode.NotFound);
        Exists($"/repos/acme/shop/git/ref/tags/{name}");
    }

    private void Compared(string head, string status) =>
        _http.Respond($"/repos/acme/shop/compare/main...{head}", JsonSerializer.Serialize(new { status }));

    /// <summary>Answers a moment late, and counts how many requests wait for their answer at once.</summary>
    private sealed class SlowAnswers(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private readonly Lock _lock = new();
        private int _waiting;

        public int MostAtOnce { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                MostAtOnce = Math.Max(MostAtOnce, ++_waiting);
            }

            try
            {
                await Task.Delay(20, cancellationToken);
                lock (_lock)
                {
                    return base.SendAsync(request, cancellationToken).GetAwaiter().GetResult();
                }
            }
            finally
            {
                lock (_lock)
                {
                    _waiting--;
                }
            }
        }
    }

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

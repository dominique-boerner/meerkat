using System.Net;
using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Tests.Git;

/// <summary>How the providers find the jobs of a run that failed and read the end of their logs.</summary>
public class GitJobLogTests
{
    private static readonly GitProject GitLabProject = new("7", "shop/shop-core");
    private static readonly GitProject GitHubRepository = new("acme/shop", "acme/shop");

    private readonly FakeHttpHandler _http = new();

    [Fact]
    public async Task GitLab_ReadsTheLogsOfTheJobsThatFailed_TheFirstOneFirst()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs?scope[]=failed", """
                [
                  {"id":505,"stage":"test","name":"integration","status":"failed"},
                  {"id":503,"stage":"build","name":"image","status":"failed"}
                ]
                """)
            .Respond("/api/v4/projects/7/jobs/503/trace", "\u001b[32;1m$ docker push\u001b[0;m\nerror: failed to push: 503 Service Unavailable\n")
            .Respond("/api/v4/projects/7/jobs/505/trace", "skipped tests\n");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None);

        Assert.Equal(
            [
                new FailedJob("build · image", "$ docker push\nerror: failed to push: 503 Service Unavailable"),
                new FailedJob("test · integration", "skipped tests"),
            ],
            jobs);
    }

    [Fact]
    public async Task GitLab_ReadsOnlyAFewLogsWhereEverythingFailed()
    {
        var failed = string.Join(',', Enumerable.Range(1, 12).Select(id => $$"""{"id":{{id}},"stage":"test","name":"shard {{id}}","status":"failed"}"""));
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs", $"[{failed}]")
            .Respond("/api/v4/projects/7/jobs/", "boom\n");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None);

        Assert.Equal(["test · shard 1", "test · shard 2", "test · shard 3"], jobs.Select(job => job.Name));
        Assert.Equal(3, _http.Requests.Count(request => request.EndsWith("/trace", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task GitLab_WithoutAFailedJob_ReadsNoLog()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs", "[]");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        Assert.Empty(await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None));

        // The jobs, and the jobs that start other pipelines, which GitLab lists apart.
        Assert.Equal(2, _http.Requests.Count);
    }

    [Fact]
    public async Task GitLab_APipelineThatFailedInOneItStarted_ReadsTheLogsOfThatOne()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs?scope[]=failed", "[]")
            .Respond("/api/v4/projects/7/pipelines/102/bridges?scope[]=failed", """
                [{"id":510,"stage":"deploy","name":"shop","status":"failed","downstream_pipeline":{"id":900,"project_id":7,"status":"failed","web_url":"https://gitlab.example.com/p/900"}}]
                """)
            .Respond("/api/v4/projects/7/pipelines/900/jobs?scope[]=failed", """[{"id":520,"stage":"test","name":"unit","status":"failed"}]""")
            .Respond("/api/v4/projects/7/pipelines/900/bridges?scope[]=failed", "[]")
            .Respond("/api/v4/projects/7/jobs/520/trace", "1 test failed\n");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None);

        Assert.Equal([new FailedJob("deploy · shop › test · unit", "1 test failed")], jobs);
    }

    [Fact]
    public async Task GitLab_APipelineStartedInAnotherProject_IsReadThere_AndSoIsTheOneItStarted()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs?scope[]=failed", """[{"id":505,"stage":"test","name":"lint","status":"failed"}]""")
            .Respond("/api/v4/projects/7/pipelines/102/bridges?scope[]=failed", """
                [{"id":510,"stage":"deploy","name":"portal","status":"failed","downstream_pipeline":{"id":900,"project_id":9,"status":"failed"}}]
                """)
            .Respond("/api/v4/projects/9/pipelines/900/jobs?scope[]=failed", "[]")
            .Respond("/api/v4/projects/9/pipelines/900/bridges?scope[]=failed", """
                [{"id":530,"stage":"e2e","name":"browsers","status":"failed","downstream_pipeline":{"id":901,"project_id":9,"status":"failed"}}]
                """)
            .Respond("/api/v4/projects/9/pipelines/901/jobs?scope[]=failed", """[{"id":540,"stage":"run","name":"firefox","status":"failed"}]""")
            .Respond("/api/v4/projects/7/jobs/505/trace", "unused import\n")
            .Respond("/api/v4/projects/9/jobs/540/trace", "timeout\n");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None);

        Assert.Equal(
            [
                new FailedJob("test · lint", "unused import"),
                new FailedJob("deploy · portal › e2e · browsers › run · firefox", "timeout"),
            ],
            jobs);
    }

    [Fact]
    public async Task GitLab_APipelineItStartedThatMayNotBeRead_IsSaidSo_AndTheOtherJobsAreStillRead()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs?scope[]=failed", """[{"id":505,"stage":"test","name":"lint","status":"failed"}]""")
            .Respond("/api/v4/projects/7/pipelines/102/bridges?scope[]=failed", """
                [{"id":510,"stage":"deploy","name":"portal","status":"failed","downstream_pipeline":{"id":900,"project_id":9,"status":"failed"}}]
                """)
            .Respond("/api/v4/projects/9/", "{}", HttpStatusCode.Forbidden)
            .Respond("/api/v4/projects/7/jobs/505/trace", "unused import\n");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None);

        Assert.Equal(
            [
                new FailedJob("test · lint", "unused import"),
                new FailedJob("deploy · portal", string.Empty, "The pipeline it started could not be read: GitLab responded with 403. The access token may lack the required scope."),
            ],
            jobs);
    }

    [Fact]
    public async Task GitLab_AJobThatStartedNoPipeline_SaysWhy()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs?scope[]=failed", "[]")
            .Respond("/api/v4/projects/7/pipelines/102/bridges?scope[]=failed", """
                [{"id":510,"stage":"deploy","name":"shop","status":"failed","failure_reason":"downstream_pipeline_creation_failed","downstream_pipeline":null}]
                """);
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None);

        Assert.Equal([new FailedJob("deploy · shop", string.Empty, "It was to start another pipeline and started none: downstream pipeline creation failed.")], jobs);
    }

    [Fact]
    public async Task GitLab_PipelinesThatStartOneAnotherWithoutEnd_AreNotFollowedForever()
    {
        // Every pipeline of the project answers that it failed in the one it started.
        _http.Respond("/api/v4/projects/7/pipelines/", "[]")
            .Respond("/api/v4/projects/7/pipelines/102/bridges", Bridge(510, 103))
            .Respond("/api/v4/projects/7/pipelines/103/bridges", Bridge(511, 104))
            .Respond("/api/v4/projects/7/pipelines/104/bridges", Bridge(512, 105));
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var job = Assert.Single(await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None));

        Assert.Equal("deploy · next › deploy · next › deploy · next", job.Name);
        Assert.Equal("The pipeline it started failed; Meerkat does not follow pipelines that deep. See https://gitlab.example.com/p/105", job.Note);
        Assert.DoesNotContain(_http.Requests, request => request.Contains("/pipelines/105/"));

        static string Bridge(int id, int started) =>
            $$$"""[{"id":{{{id}}},"stage":"deploy","name":"next","status":"failed","downstream_pipeline":{"id":{{{started}}},"project_id":7,"web_url":"https://gitlab.example.com/p/{{{started}}}"}}]""";
    }

    [Fact]
    public async Task GitLab_APipelineItStartedThatNamesNoFailedJob_IsSaidSo()
    {
        _http.Respond("/api/v4/projects/7/pipelines/", "[]")
            .Respond("/api/v4/projects/7/pipelines/102/bridges", """
                [{"id":510,"stage":"deploy","name":"shop","status":"failed","downstream_pipeline":{"id":900,"project_id":7}}]
                """);
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var job = Assert.Single(await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None));

        Assert.Equal(new FailedJob("deploy · shop", string.Empty, "The pipeline it started failed, and GitLab names no job of it that failed."), job);
    }

    [Fact]
    public async Task GitLab_ALogThatMayNotBeRead_IsSaidOfItsJob_AndTheOtherLogsAreStillRead()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs", """
                [
                  {"id":503,"stage":"build","name":"image","status":"failed","failure_reason":"script_failure"},
                  {"id":505,"stage":"test","name":"unit","status":"failed","failure_reason":"stuck_or_timeout_failure"}
                ]
                """)
            .Respond("/api/v4/projects/7/jobs/503/trace", "{}", HttpStatusCode.Forbidden)
            .Respond("/api/v4/projects/7/jobs/505/trace", "no runner\n");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None);

        Assert.Equal(
            [
                new FailedJob("build · image", string.Empty, "Its log could not be read: GitLab responded with 403. The access token may lack the required scope.") { Reason = "script failure" },
                new FailedJob("test · unit", "no runner") { Reason = "stuck or timeout failure" },
            ],
            jobs);
    }

    [Fact]
    public async Task GitLab_ATokenThatIsRefused_IsStillAFailureOfTheProvider()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs", """[{"id":503,"stage":"build","name":"image","status":"failed"}]""")
            .Respond("/api/v4/projects/7/jobs/503/trace", "{}", HttpStatusCode.Unauthorized);
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None));

        Assert.Equal(GitFailureKind.Unauthorized, exception.Kind);
    }

    [Fact]
    public async Task GitLab_KeepsTheErrorsThatStandBeforeTheEndOfALog()
    {
        var tidyingUp = string.Join('\n', Enumerable.Range(1, JobLog.DefaultLines).Select(number => $"Removing layer {number}"));
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs", """[{"id":503,"stage":"test","name":"unit","status":"failed"}]""")
            .Respond("/api/v4/projects/7/jobs/503/trace", $"$ npm test\nOrderTests > imports an order FAILED\n  expected 3 but was 2\n42 tests completed, 1 failed\nrest\n{tidyingUp}\n");
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var job = Assert.Single(await provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None));

        Assert.StartsWith("Removing layer 1\n", job.Log);
        Assert.Equal("$ npm test\nOrderTests > imports an order FAILED\n  expected 3 but was 2\n42 tests completed, 1 failed\nrest", job.Errors);
    }

    [Fact]
    public async Task GitHub_NamesTheStepAJobFailedIn()
    {
        _http.Respond("/repos/acme/shop/actions/runs/9002/jobs", """
                {"jobs":[{"id":2,"name":"test","status":"completed","conclusion":"failure","steps":[
                  {"name":"Set up job","conclusion":"success"},
                  {"name":"Run tests","conclusion":"failure"},
                  {"name":"Upload","conclusion":"skipped"}
                ]}]}
                """)
            .Respond("/repos/acme/shop/actions/jobs/2/logs", "boom\n");
        using var provider = new GitHubProvider(_http.CreateClient("https://api.github.com/"), new Uri("https://github.com"));

        var job = Assert.Single(await provider.GetFailedJobsAsync(Run(GitHubRepository, "9002"), CancellationToken.None));

        Assert.Equal(new FailedJob("test", "boom") { Reason = "in the step \"Run tests\"" }, job);
    }

    [Fact]
    public async Task GitHub_ReadsTheLogsOfTheJobsThatFailed()
    {
        _http.Respond("/repos/acme/shop/actions/runs/9002/jobs", """
                {"jobs":[
                  {"id":1,"name":"build","status":"completed","conclusion":"success"},
                  {"id":2,"name":"test","status":"completed","conclusion":"failure"},
                  {"id":3,"name":"deploy","status":"completed","conclusion":"skipped"}
                ]}
                """)
            .Respond("/repos/acme/shop/actions/jobs/2/logs", "2026-12-02T13:55:02.7654321Z npm ERR! ENOSPC: no space left on device\n2026-12-02T13:55:03.0000000Z ##[error]Process completed with exit code 1.\n");
        using var provider = new GitHubProvider(_http.CreateClient("https://api.github.com/"), new Uri("https://github.com"));

        var jobs = await provider.GetFailedJobsAsync(Run(GitHubRepository, "9002"), CancellationToken.None);

        Assert.Equal([new FailedJob("test", "npm ERR! ENOSPC: no space left on device\nProcess completed with exit code 1.")], jobs);

        // Only the latest attempt of each job counts, and only the log of the one that failed is fetched.
        Assert.Contains(_http.Requests, request => request.Contains("/runs/9002/jobs?filter=latest"));
        Assert.Equal(2, _http.Requests.Count);
    }

    private static PipelineRun Run(GitProject project, string id) =>
        new(project, id, $"#{id}", "main", null, PipelineStatus.Failed, DateTimeOffset.UtcNow, null, string.Empty);
}

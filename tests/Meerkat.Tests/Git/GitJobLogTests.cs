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
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task GitLab_ALogThatMayNotBeRead_IsAFailureOfTheProvider()
    {
        _http.Respond("/api/v4/projects/7/pipelines/102/jobs", """[{"id":503,"stage":"build","name":"image","status":"failed"}]""")
            .Respond("/api/v4/projects/7/jobs/503/trace", "{}", HttpStatusCode.Forbidden);
        using var provider = new GitLabProvider(_http.CreateClient("https://gitlab.example.com/api/v4/"), new Uri("https://gitlab.example.com"));

        var exception = await Assert.ThrowsAsync<GitProviderException>(() => provider.GetFailedJobsAsync(Run(GitLabProject, "102"), CancellationToken.None));

        Assert.Contains("403", exception.Message);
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

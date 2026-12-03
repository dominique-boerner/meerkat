namespace Meerkat.Widgets.Git.Providers;

/// <summary>The latest run of a branch, and the way to ask whether that branch is still there.</summary>
internal sealed class LatestRun(PipelineRun run, Func<CancellationToken, Task<bool>> refExistsAsync)
{
    public PipelineRun Run => run;

    public Task<bool> RefExistsAsync(CancellationToken cancellationToken) => refExistsAsync(cancellationToken);
}

/// <summary>
/// Chooses the runs that are listed. The list is kept short, but not at the cost of a failure or of a
/// project: what turns the status red has to be found in it.
/// </summary>
internal static class RunSelection
{
    private const int RunsPerProject = 3;
    private const int MaxRuns = 8;

    /// <param name="projects">Per project, the latest run of each branch, newest first.</param>
    /// <returns>
    /// The newest run of every project and every failed run, however many these are, filled up with the
    /// newest of the others; newest first.
    /// </returns>
    public static async Task<IReadOnlyList<PipelineRun>> SelectAsync(
        IReadOnlyList<IReadOnlyList<LatestRun>> projects,
        CancellationToken cancellationToken)
    {
        var newestPerProject = projects.Where(runs => runs.Count > 0).Select(runs => runs[0]).ToList();
        var all = projects.SelectMany(runs => runs).OrderByDescending(latest => latest.Run.UpdatedAt).ToList();

        // A branch keeps its last run after it was deleted. A failure that is too old to be listed anyway
        // is only listed while its branch exists, or old failures would pile up for good.
        var recent = Fill(newestPerProject, all);
        var older = all.Where(latest => latest.Run.Status == PipelineStatus.Failed && !recent.Contains(latest)).ToList();
        var exists = await Task.WhenAll(older.Select(latest => latest.RefExistsAsync(cancellationToken))).ConfigureAwait(false);
        var gone = older.Where((_, index) => !exists[index]).ToHashSet();

        var remaining = all.Where(latest => !gone.Contains(latest)).ToList();
        var failed = remaining.Where(latest => latest.Run.Status == PipelineStatus.Failed);
        var listed = Fill(newestPerProject.Concat(failed), remaining);
        return [.. all.Where(listed.Contains).Select(latest => latest.Run)];
    }

    /// <summary>Adds the newest of the others to the runs that are listed in any case, as long as there is room.</summary>
    private static HashSet<LatestRun> Fill(IEnumerable<LatestRun> inAnyCase, IReadOnlyList<LatestRun> newestFirst)
    {
        var listed = inAnyCase.ToHashSet();
        foreach (var latest in newestFirst)
        {
            if (listed.Count >= MaxRuns)
            {
                break;
            }

            if (!listed.Contains(latest) && listed.Count(other => other.Run.Project == latest.Run.Project) < RunsPerProject)
            {
                listed.Add(latest);
            }
        }

        return listed;
    }
}

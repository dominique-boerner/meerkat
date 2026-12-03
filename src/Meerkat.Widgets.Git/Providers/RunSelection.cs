namespace Meerkat.Widgets.Git.Providers;

/// <summary>What became of the branch, tag or merge request a run was started for.</summary>
internal enum RefState
{
    /// <summary>Still there and not merged, or the default branch; also where that cannot be told.</summary>
    Open,

    /// <summary>Merged into the default branch.</summary>
    Merged,

    /// <summary>Deleted or closed.</summary>
    Gone,
}

/// <summary>The latest run of a branch, and the way to ask what became of that branch.</summary>
internal sealed class LatestRun(PipelineRun run, Func<CancellationToken, Task<RefState>> getRefStateAsync)
{
    public PipelineRun Run => run;

    public Task<RefState> GetRefStateAsync(CancellationToken cancellationToken) => getRefStateAsync(cancellationToken);
}

/// <summary>
/// Chooses the runs that are listed. The list is kept short, but not at the cost of a failure or of a
/// project: what turns the status red has to be found in it.
/// </summary>
internal static class RunSelection
{
    /// <param name="projects">Per project, the latest run of each branch, newest first.</param>
    /// <param name="runsPerProject">How many runs of one project fill up the list at most.</param>
    /// <param name="maxRuns">How long the list is filled up.</param>
    /// <returns>
    /// The newest run of every project and every failed run that still matters, however many these are,
    /// filled up with the newest of the others; newest first.
    /// </returns>
    public static async Task<IReadOnlyList<PipelineRun>> SelectAsync(
        IReadOnlyList<IReadOnlyList<LatestRun>> projects,
        int runsPerProject,
        int maxRuns,
        CancellationToken cancellationToken)
    {
        var newestPerProject = projects.Where(runs => runs.Count > 0).Select(runs => runs[0]).ToList();
        var all = projects.SelectMany(runs => runs).OrderByDescending(latest => latest.Run.UpdatedAt).ToList();

        // A branch keeps its last run after it was merged or deleted, so every failure is looked into.
        var recent = Fill(newestPerProject, all, runsPerProject, maxRuns);
        var failed = all.Where(latest => latest.Run.Status == PipelineStatus.Failed).ToList();
        var states = await Task.WhenAll(failed.Select(latest => latest.GetRefStateAsync(cancellationToken))).ConfigureAwait(false);
        var settled = failed.Zip(states).Where(found => found.Second != RefState.Open).ToDictionary(found => found.First, found => found.Second);

        // A merged or deleted branch needs nothing done any more. Its failure is only listed where it is recent
        // enough to be listed anyway, or old failures would pile up for good.
        var remaining = all.Where(latest => recent.Contains(latest) || !settled.ContainsKey(latest)).ToList();

        // A recent failure of a deleted branch stays a failure: it may be the news that something broke.
        var stillFailing = remaining.Where(latest =>
            latest.Run.Status == PipelineStatus.Failed && settled.GetValueOrDefault(latest) != RefState.Merged);
        var listed = Fill(newestPerProject.Concat(stillFailing), remaining, runsPerProject, maxRuns);
        return [.. all
            .Where(listed.Contains)
            .Select(latest => settled.GetValueOrDefault(latest) == RefState.Merged ? latest.Run with { IsMerged = true } : latest.Run)];
    }

    /// <summary>Adds the newest of the others to the runs that are listed in any case, as long as there is room.</summary>
    private static HashSet<LatestRun> Fill(
        IEnumerable<LatestRun> inAnyCase,
        IReadOnlyList<LatestRun> newestFirst,
        int runsPerProject,
        int maxRuns)
    {
        var listed = inAnyCase.ToHashSet();
        foreach (var latest in newestFirst)
        {
            if (listed.Count >= maxRuns)
            {
                break;
            }

            if (!listed.Contains(latest) && listed.Count(other => other.Run.Project == latest.Run.Project) < runsPerProject)
            {
                listed.Add(latest);
            }
        }

        return listed;
    }
}

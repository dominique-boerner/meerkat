using System.Globalization;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>What became of the branch, tag or merge request a run was started for.</summary>
internal enum RefState
{
    /// <summary>A branch that is not merged, an open merge request, or the default branch; also where that cannot be told.</summary>
    Open,

    /// <summary>A tag that is still there. It counts like <see cref="Open"/> until a newer tag made it good.</summary>
    Tag,

    /// <summary>Merged into the default branch.</summary>
    Merged,

    /// <summary>Deleted or closed.</summary>
    Gone,

    /// <summary>A tag, and the same workflow succeeded on a newer tag since.</summary>
    Superseded,
}

/// <param name="IsLasting">Whether this stays true for the run that was asked about.</param>
internal readonly record struct RefAnswer(RefState State, bool IsLasting = false);

/// <summary>The latest run of a branch or tag, and what it takes to learn what became of it.</summary>
/// <param name="repository">The repository the ref is in; a fork for a pull request from one.</param>
/// <param name="workflow">Runs with the same value here are runs of the same thing.</param>
/// <param name="askAsync">Null where nothing needs to be asked, as for the default branch.</param>
internal sealed class LatestRun(
    PipelineRun run,
    string repository,
    string workflow,
    Func<CancellationToken, Task<RefAnswer>>? askAsync)
{
    public PipelineRun Run => run;

    public string Repository => repository;

    public string Workflow => workflow;

    public bool IsOwn => string.Equals(repository, run.Project.Id, StringComparison.OrdinalIgnoreCase);

    public Func<CancellationToken, Task<RefAnswer>>? AskAsync => askAsync;

    /// <summary>
    /// Asks whether a later run took the place of this one. Null where the list would have named that run itself,
    /// as it does unless it holds the runs of one person only.
    /// </summary>
    public Func<CancellationToken, Task<bool>>? IsOvertakenAsync { get; init; }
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
    /// <param name="refs">What is known about the refs of failed runs, and the way to learn more.</param>
    /// <param name="listTagsAsync">Names the tags of a project.</param>
    /// <returns>
    /// The newest run of every project and every failed run that still matters, however many these are,
    /// filled up with the newest of the others; newest first.
    /// </returns>
    public static async Task<IReadOnlyList<PipelineRun>> SelectAsync(
        IReadOnlyList<IReadOnlyList<LatestRun>> projects,
        int runsPerProject,
        int maxRuns,
        RefLookups refs,
        Func<GitProject, CancellationToken, Task<IReadOnlySet<string>>> listTagsAsync,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // A failure that a later run overtook is not the state of its branch any more, so it is none of the runs
        // to choose from.
        var overtaken = await refs
            .OvertakenAsync(
                [.. projects
                    .SelectMany(runs => runs)
                    .Where(latest => latest.Run.Status == PipelineStatus.Failed)
                    .OrderByDescending(latest => latest.Run.UpdatedAt)],
                now,
                cancellationToken)
            .ConfigureAwait(false);
        var current = projects.Select(runs => runs.Where(latest => !overtaken.Contains(latest)).ToList()).ToList();

        var newestPerProject = current.Where(runs => runs.Count > 0).Select(runs => runs[0]).ToList();
        var all = current.SelectMany(runs => runs).OrderByDescending(latest => latest.Run.UpdatedAt).ToList();

        // A branch keeps its last run after it was merged or deleted, so every failure is looked into.
        var recent = Fill(newestPerProject, all, runsPerProject, maxRuns);
        var failed = all.Where(latest => latest.Run.Status == PipelineStatus.Failed).ToList();
        var states = await refs.ResolveAsync(failed, now, cancellationToken).ConfigureAwait(false);

        var settled = new Dictionary<LatestRun, RefState>();
        foreach (var latest in failed)
        {
            var state = states[latest];
            if (state == RefState.Tag)
            {
                var later = SucceededLater(latest, all);
                if (later.Count > 0)
                {
                    var tags = await refs.TagsAsync(latest.Run.Project, listTagsAsync, now, cancellationToken).ConfigureAwait(false);
                    if (later.Any(other => tags.Contains(other.Run.Ref)))
                    {
                        refs.Supersede(latest);
                        state = RefState.Superseded;
                    }
                }
            }

            if (state is not (RefState.Open or RefState.Tag))
            {
                settled[latest] = state;
            }
        }

        // A merged or deleted branch needs nothing done any more, nor does a tag that a newer one made good. Its
        // failure is only listed where it is recent enough to be listed anyway, or old failures would pile up.
        var remaining = all.Where(latest => recent.Contains(latest) || !settled.ContainsKey(latest)).ToList();

        // A recent failure of a deleted branch stays a failure: it may be the news that something broke.
        var stillFailing = remaining.Where(latest =>
            latest.Run.Status == PipelineStatus.Failed
            && settled.GetValueOrDefault(latest) is not (RefState.Merged or RefState.Superseded));
        var listed = Fill(newestPerProject.Concat(stillFailing), remaining, runsPerProject, maxRuns);
        return [.. all
            .Where(listed.Contains)
            .Select(latest => settled.GetValueOrDefault(latest) switch
            {
                RefState.Merged => latest.Run with { IsMerged = true },
                RefState.Superseded => latest.Run with { IsSuperseded = true },
                _ => latest.Run,
            })];
    }

    /// <summary>
    /// The successful runs of the same workflow on other refs that were started after the failed one. If one of
    /// these refs is a tag, the failure is made good: a release that failed is not run again once the next one is
    /// out. Which run is the newer one their ids tell: they count up, and stay when a run is repeated.
    /// </summary>
    private static List<LatestRun> SucceededLater(LatestRun failed, IReadOnlyList<LatestRun> all) =>
        [.. all.Where(other =>
            other.Run.Status == PipelineStatus.Success
            && other.Run.Project == failed.Run.Project
            && other.IsOwn
            && other.Workflow == failed.Workflow
            && other.Run.Ref != failed.Run.Ref
            && IdOf(other.Run) > IdOf(failed.Run))];

    private static long IdOf(PipelineRun run) =>
        long.TryParse(run.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;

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

using System.Collections.Concurrent;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>
/// Asks what became of the refs of failed runs, and keeps the questions in bounds: one per ref and refresh, not
/// more than a few refs per refresh and a few requests at a time, and what may change is asked again only after a
/// while. A ref that was not asked about yet counts as open.
/// </summary>
internal sealed class RefLookups
{
    private const int RefsPerRefresh = 10;
    private const int RequestsAtOnce = 4;
    private static readonly TimeSpan Remembered = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _requests = new(RequestsAtOnce);

    // What stays true, by run: merged, deleted, or a tag that a newer one made good.
    private readonly ConcurrentDictionary<(string Project, string RunId), RefState> _lasting = new();

    // What may change, by ref, with the time it was asked.
    private readonly ConcurrentDictionary<(string Project, string Repository, string Ref), (RefState State, DateTimeOffset AskedAt)> _recent = new();
    private readonly ConcurrentDictionary<string, (IReadOnlySet<string> Names, DateTimeOffset AskedAt)> _tags = new();

    // The stages of a failed run, which stand still until the run changes.
    private readonly ConcurrentDictionary<(string Project, string RunId), (DateTimeOffset UpdatedAt, IReadOnlyList<PipelineStage> Stages)> _failedStages = new();

    /// <summary>Sends a request once fewer than a few others are on their way.</summary>
    public async Task<TResult> LimitedAsync<TResult>(
        Func<CancellationToken, Task<TResult>> request,
        CancellationToken cancellationToken)
    {
        await _requests.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await request(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _requests.Release();
        }
    }

    /// <summary>The stages of a run; those of a failed run are read once and then only after it changed.</summary>
    public async Task<IReadOnlyList<PipelineStage>> StagesAsync(
        PipelineRun run,
        Func<CancellationToken, Task<IReadOnlyList<PipelineStage>>> readAsync,
        CancellationToken cancellationToken)
    {
        var key = (run.Project.Id, run.Id);
        var hasFailed = run.Status == PipelineStatus.Failed;
        if (hasFailed && _failedStages.TryGetValue(key, out var known) && known.UpdatedAt == run.UpdatedAt)
        {
            return known.Stages;
        }

        var stages = await LimitedAsync(readAsync, cancellationToken).ConfigureAwait(false);
        if (hasFailed)
        {
            _failedStages[key] = (run.UpdatedAt, stages);
        }

        return stages;
    }

    /// <param name="failed">The failed runs, newest first.</param>
    public async Task<IReadOnlyDictionary<LatestRun, RefState>> ResolveAsync(
        IReadOnlyList<LatestRun> failed,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // The workflows of a branch share one question. Refs never asked about come first, then those whose
        // answer is the oldest, so that none waits for ever behind the others.
        var due = failed
            .Where(latest => latest.AskAsync is not null && !_lasting.ContainsKey(RunKey(latest)))
            .GroupBy(RefKey)
            .Select(runs => (Runs: runs.ToList(), AskedAt: _recent.TryGetValue(runs.Key, out var found) ? found.AskedAt : DateTimeOffset.MinValue))
            .Where(question => now - question.AskedAt >= Remembered)
            .OrderBy(question => question.AskedAt)
            .Take(RefsPerRefresh)
            .ToList();

        await Task.WhenAll(due.Select(async question =>
        {
            var latest = question.Runs[0];
            var answer = await LimitedAsync(latest.AskAsync!, cancellationToken).ConfigureAwait(false);
            if (!answer.IsLasting)
            {
                _recent[RefKey(latest)] = (answer.State, now);
                return;
            }

            // A later run on the same ref is asked about anew.
            _recent.TryRemove(RefKey(latest), out _);
            foreach (var run in question.Runs)
            {
                _lasting[RunKey(run)] = answer.State;
            }
        })).ConfigureAwait(false);

        return failed.ToDictionary(latest => latest, StateOf);
    }

    /// <summary>Remembers for good that a newer tag made up for this failure.</summary>
    public void Supersede(LatestRun latest) => _lasting[RunKey(latest)] = RefState.Superseded;

    /// <summary>The tags of a project, asked for again only after a while.</summary>
    public async Task<IReadOnlySet<string>> TagsAsync(
        GitProject project,
        Func<GitProject, CancellationToken, Task<IReadOnlySet<string>>> listAsync,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (_tags.TryGetValue(project.Id, out var known) && now - known.AskedAt < Remembered)
        {
            return known.Names;
        }

        var names = await LimitedAsync(token => listAsync(project, token), cancellationToken).ConfigureAwait(false);
        _tags[project.Id] = (names, now);
        return names;
    }

    private RefState StateOf(LatestRun latest)
    {
        if (_lasting.TryGetValue(RunKey(latest), out var lasting))
        {
            return lasting;
        }

        return latest.AskAsync is not null && _recent.TryGetValue(RefKey(latest), out var recent) ? recent.State : RefState.Open;
    }

    private static (string Project, string RunId) RunKey(LatestRun latest) => (latest.Run.Project.Id, latest.Run.Id);

    private static (string Project, string Repository, string Ref) RefKey(LatestRun latest) =>
        (latest.Run.Project.Id, latest.Repository, latest.Run.Ref);
}

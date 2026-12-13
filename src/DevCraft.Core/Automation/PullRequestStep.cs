using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// The part of the loop that talks to GitHub and the network (WI-145 R13): it takes the lock to pick work and to apply
/// results, and never holds it while <c>gh</c> or <c>git fetch</c> runs. One at a time; whatever was read is checked against
/// the Feature again before it is applied.
/// </summary>
public sealed class PullRequestStep(IEngineGate gate, PullRequestMonitor monitor, PullRequestMerger merger, IGitInspector git, IServiceActivityLog? log = null)
{
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;
    private int _running;

    public async Task<PullRequestStepReport> RunAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return PullRequestStepReport.Nothing;
        }

        try
        {
            var changed = await PollAsync(cancellationToken);
            changed |= await PrepareReviewFoldersAsync(cancellationToken);
            changed |= await MergeAsync(cancellationToken);
            return new PullRequestStepReport(changed, await gate.WithEngineAsync((engine, _) => engine.NextPollIn(), cancellationToken));
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    private async Task<bool> PollAsync(CancellationToken cancellationToken)
    {
        var changed = false;
        foreach (var poll in await gate.WithEngineAsync((engine, _) => engine.DuePolls(), cancellationToken))
        {
            changed |= await GuardAsync("read", poll.FeatureId, async () =>
            {
                var read = await monitor.ReadAsync(poll.Location, poll.Branch, cancellationToken);
                return await gate.WithEngineAsync((engine, _) => engine.ApplyPoll(poll, read), cancellationToken);
            });
        }

        return changed;
    }

    /// <summary>The free review copies first, then the Feature's own (RG-8); a copy that cannot be prepared is passed over.</summary>
    private async Task<bool> PrepareReviewFoldersAsync(CancellationToken cancellationToken)
    {
        var changed = false;
        foreach (var featureId in await gate.WithEngineAsync((engine, _) => engine.FeaturesWithoutReviewFolder(), cancellationToken))
        {
            changed |= await GuardAsync("review folder", featureId, async () =>
            {
                var tried = new HashSet<Guid>();
                var problems = new List<string>();
                while (await gate.WithEngineAsync((engine, _) => engine.ReserveReviewFolder(featureId, tried), cancellationToken) is { } request)
                {
                    tried.Add(request.RepoId);
                    GitPrepareResult result;
                    try
                    {
                        result = await Task.Run(() => git.PrepareBranch(request.Path, request.Branch, request.Commit), cancellationToken);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        result = new GitPrepareResult(false, $"{request.Path}: {exception.Message}");
                    }

                    if (await gate.WithEngineAsync((engine, _) => engine.FinishReviewFolder(request, result.Ok), CancellationToken.None))
                    {
                        return true;
                    }

                    if (!result.Ok)
                    {
                        problems.Add(result.Detail);
                    }
                }

                return await gate.WithEngineAsync((engine, _) => engine.FailReviewFolder(featureId,
                    problems.Count == 0 ? "no copy of the Project is free." : string.Join(" ", problems)), cancellationToken);
            });
        }

        return changed;
    }

    /// <summary>
    /// One merge at a time, oldest Feature first (R29). After a request into a base, the other Features on that base are only
    /// read again: what was known about them is out of date.
    /// </summary>
    private async Task<bool> MergeAsync(CancellationToken cancellationToken)
    {
        var changed = false;
        var used = new HashSet<string>();
        foreach (var candidate in await gate.WithEngineAsync((engine, _) => engine.MergeCandidates(), cancellationToken))
        {
            changed |= await GuardAsync("merge", candidate.Poll.FeatureId, async () =>
            {
                if (used.Contains(candidate.BaseKey))
                {
                    return await gate.WithEngineAsync((engine, _) => engine.MakePollDue(candidate.Poll.FeatureId), cancellationToken);
                }

                // The last check (R23): everything GitHub knows is read again, then decided and saved under the lock.
                var rules = await merger.ReadRulesAsync(candidate.Poll.Location, candidate.BaseRef, cancellationToken);
                var last = await monitor.ReadAsync(candidate.Poll.Location, candidate.Poll.Branch, cancellationToken);
                if (await gate.WithEngineAsync((engine, _) => engine.BeginMerge(candidate, last, rules), cancellationToken) is not { } request
                    || !await gate.WithEngineAsync((engine, _) => engine.ConfirmMerge(request), cancellationToken))
                {
                    return true;
                }

                used.Add(candidate.BaseKey);
                var sent = await merger.SendAsync(request, cancellationToken);
                var after = await monitor.ReadAsync(candidate.Poll.Location, candidate.Poll.Branch, cancellationToken);
                return await gate.WithEngineAsync((engine, _) => engine.FinishMerge(request, sent, after), cancellationToken);
            });
        }

        return changed;
    }

    /// <summary>One Feature's problem is logged and never stops the others.</summary>
    private async Task<bool> GuardAsync(string what, Guid featureId, Func<Task<bool>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Log(LogLevel.Error, "AutoMerge", what, $"The pull request step failed for Feature {featureId}: {exception.Message}");
            return false;
        }
    }
}

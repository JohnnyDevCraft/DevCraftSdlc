namespace DevCraft.Core.Automation;

/// <summary>
/// Which copies pull request reviews hold (WI-145 R12), from before the copy is prepared, which happens without the loop's
/// lock, until the last review at that commit ended. In memory: after a restart the copies are prepared again.
/// </summary>
public sealed class ReviewFolders
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, ReviewFolder> _folders = [];
    private readonly Dictionary<Guid, string> _problems = [];

    public IReadOnlyList<ReviewFolder> All()
    {
        lock (_gate)
        {
            return [.. _folders.Values];
        }
    }

    /// <summary>False when another Feature holds the copy.</summary>
    public bool TryReserve(Guid featureId, Guid repoId, string path, string commit)
    {
        lock (_gate)
        {
            if (_folders.Values.Any(f => f.RepoId == repoId && f.FeatureId != featureId))
            {
                return false;
            }

            _folders[featureId] = new ReviewFolder(featureId, repoId, path, commit, Ready: false);
            return true;
        }
    }

    public void MarkReady(Guid featureId, string commit)
    {
        lock (_gate)
        {
            if (_folders.TryGetValue(featureId, out var folder) && folder.Commit == commit)
            {
                _folders[featureId] = folder with { Ready = true };
                _problems.Remove(featureId);
            }
        }
    }

    public string? ReadyPath(Guid featureId, string commit)
    {
        lock (_gate)
        {
            return _folders.TryGetValue(featureId, out var folder) && folder.Ready && folder.Commit == commit ? folder.Path : null;
        }
    }

    public void Release(Guid featureId)
    {
        lock (_gate)
        {
            _folders.Remove(featureId);
        }
    }

    /// <summary>Why no copy could be prepared; null clears it.</summary>
    public void SetProblem(Guid featureId, string? problem)
    {
        lock (_gate)
        {
            if (problem is null)
            {
                _problems.Remove(featureId);
            }
            else
            {
                _problems[featureId] = problem;
            }
        }
    }

    public string? ProblemOf(Guid featureId)
    {
        lock (_gate)
        {
            return _problems.GetValueOrDefault(featureId);
        }
    }
}

using System.Collections.Concurrent;

namespace DevCraft.Core.Git;

/// <summary>
/// The remotes of a copy, kept for a few seconds for display labels only (PR #16 review S3): the board, the Feature list
/// and the Work Item detail would otherwise start <c>git remote</c> for every row on every request. Cleared after each
/// tick. Push, pull request and completion decisions never read it; they read Git live (R6.2).
/// </summary>
public sealed class RemoteDisplayCache(Func<DateTime> now)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(15);

    /// <summary>The service's one cache; the tick coordinator clears it after each tick.</summary>
    public static RemoteDisplayCache Shared { get; } = new(() => DateTime.UtcNow);

    private readonly ConcurrentDictionary<string, (RemotesResult Result, DateTime At)> _entries = new(StringComparer.Ordinal);

    public RemotesResult Read(ILocalGit git, string path)
    {
        var at = now();
        if (_entries.TryGetValue(path, out var entry) && at - entry.At < Ttl)
        {
            return entry.Result;
        }

        var result = git.Remotes(path);
        _entries[path] = (result, at);
        return result;
    }

    public void Invalidate() => _entries.Clear();
}

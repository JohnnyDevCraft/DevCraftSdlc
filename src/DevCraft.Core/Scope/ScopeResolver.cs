using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Scope;

/// <summary>
/// Matches a repository root against every tracked checkout (Repo Group path plus folder name). Pure apart from reading
/// symlinks: no match is global scope, matches of one project are that project, matches of several are never guessed.
/// A repo with no group has no path and never matches (Beta 12 R1.3, R1.4).
/// </summary>
public static class ScopeResolver
{
    public static ScopeResolution Resolve(string? launchRoot, IReadOnlyList<RepoGroup> groups, IReadOnlyList<Repo> repos,
        IReadOnlyList<Project> projects, bool? ignoreCase = null)
    {
        if (string.IsNullOrWhiteSpace(launchRoot))
        {
            return ScopeResolution.Global;
        }

        var comparison = ignoreCase ?? PathCanonicalizer.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var root = PathCanonicalizer.Canonicalize(launchRoot);
        var groupsById = groups.ToDictionary(g => g.Id);
        var names = projects.ToDictionary(p => p.Id, p => p.Name);

        var matches = new List<ScopeCandidate>();
        foreach (var repo in repos)
        {
            if (repo.RepoGroupId is not { } groupId || !groupsById.TryGetValue(groupId, out var group) || string.IsNullOrWhiteSpace(group.Path))
            {
                continue;
            }

            var checkout = PathCanonicalizer.Canonicalize(Path.Combine(WorkingCopyAllocator.ExpandHome(group.Path), repo.FolderName));
            if (string.Equals(checkout, root, comparison))
            {
                matches.Add(new ScopeCandidate(repo.ProjectId, names.GetValueOrDefault(repo.ProjectId, repo.Project?.Name ?? "(unknown project)"), repo.Id, checkout));
            }
        }

        var distinct = matches.DistinctBy(m => m.ProjectId).ToList();
        return distinct.Count switch
        {
            0 => ScopeResolution.Global,
            1 => new ScopeResolution(ScopeKind.One, distinct[0], distinct),
            _ => new ScopeResolution(ScopeKind.Many, null, distinct),
        };
    }
}

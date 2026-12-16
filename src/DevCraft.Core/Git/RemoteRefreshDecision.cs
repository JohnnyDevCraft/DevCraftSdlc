namespace DevCraft.Core.Git;

/// <summary>
/// The deterministic rules for a Project's stored remote, given what its working copies report (WI-151 R3, C1, D1). Pure:
/// no Git, no database. Offline, the only verifiable same-repository identity is <see cref="RemoteUrl.SameRepository"/>, so
/// any other difference, a rename or transfer included, is a conflict for the operator.
/// </summary>
public sealed class RemoteRefreshDecision
{
    public RemoteRefreshOutcome Decide(string stored, IReadOnlyList<OriginResult> copies, IReadOnlyList<ProjectRemote> otherProjects)
    {
        stored ??= "";
        var found = copies.Where(c => c.Kind == OriginResultKind.Found && !string.IsNullOrWhiteSpace(c.Url)).Select(c => c.Url!.Trim()).ToList();
        var unsafeOrigins = found.Where(url => !StoredRemoteUrl.IsRepositoryAddress(url)).ToList();
        if (unsafeOrigins.Count > 0)
        {
            // Never store, and so never later clone from, something that is not a repository address (security review L1).
            return new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.UnsafeOrigin, stored, stored, unsafeOrigins, null);
        }

        var repositories = found
            .GroupBy(url => RemoteUrl.Normalize(url) ?? url, StringComparer.OrdinalIgnoreCase)
            .Select(group => StoredRemoteUrl.Clean(group.First()))
            .ToList();

        if (repositories.Count == 0)
        {
            return new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.Keep, stored, stored, [], null);
        }

        if (repositories.Count > 1)
        {
            return new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.CopiesDisagree, stored, stored, repositories, null);
        }

        var origin = repositories[0];
        var duplicate = otherProjects.FirstOrDefault(p => RemoteUrl.SameRepository(p.RemoteRepoUrl, origin))?.Name;
        if (stored.Trim().Length == 0)
        {
            return new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.Fill, stored, origin, repositories, duplicate);
        }

        if (!RemoteUrl.SameRepository(stored, origin))
        {
            return new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.Conflict, stored, stored, repositories, duplicate);
        }

        var cleaned = StoredRemoteUrl.Clean(stored);
        return string.Equals(cleaned, stored, StringComparison.Ordinal)
            ? new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.NoChange, stored, stored, repositories, duplicate)
            : new RemoteRefreshOutcome(RemoteRefreshOutcomeKind.StripCredentials, stored, cleaned, repositories, duplicate);
    }
}

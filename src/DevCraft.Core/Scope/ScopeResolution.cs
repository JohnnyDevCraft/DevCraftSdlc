namespace DevCraft.Core.Scope;

/// <summary>The result of matching a launch root against the tracked checkouts.</summary>
public sealed record ScopeResolution(ScopeKind Kind, ScopeCandidate? Project, IReadOnlyList<ScopeCandidate> Candidates)
{
    public static readonly ScopeResolution Global = new(ScopeKind.None, null, []);
}

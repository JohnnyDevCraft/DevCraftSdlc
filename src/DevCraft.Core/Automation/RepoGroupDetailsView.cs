namespace DevCraft.Core.Automation;

/// <summary>A Repo Group with its working copies, for the group detail view (Req 21).</summary>
public sealed record RepoGroupDetailsView(
    Guid Id,
    string Name,
    string Path,
    bool ForPrs,
    int SortOrder,
    IReadOnlyList<RepoDetailRow> Repos);

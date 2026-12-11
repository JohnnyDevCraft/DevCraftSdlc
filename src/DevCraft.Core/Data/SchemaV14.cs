namespace DevCraft.Core.Data;

/// <summary>
/// What schema version 14 (WI-143) adds: the Repo Group manual hold, the local merge record and the reviewed commit on
/// Features, and the reviewed commit of each agent run (R4.2, R11.1, D14). Every column is nullable or defaulted, so
/// existing rows keep their meaning: groups unlocked, no merge recorded.
/// </summary>
internal static class SchemaV14
{
    /// <summary>Each column and the SQL that adds it for a provider (<c>provider, table, column</c>).</summary>
    public static readonly (string Table, string Name, Func<string, string, string, string> Add)[] Columns =
    [
        ("RepoGroups", "IsLocked", SchemaUpgrader.AddBoolColumn),
        ("RepoGroups", "LockedAt", SchemaUpgrader.AddDateColumn),
        ("RepoGroups", "LockNote", SchemaUpgrader.AddColumn),
        ("Features", "ReviewedCommit", SchemaUpgrader.AddColumn),
        ("Features", "LocalMergeStatus", (provider, table, column) => SchemaUpgrader.AddShortTextColumnNotNull(provider, table, column, "None")),
        ("Features", "MergeTargetCommit", SchemaUpgrader.AddColumn),
        ("Features", "MergedAt", SchemaUpgrader.AddDateColumn),
        ("AgentRuns", "ReviewedCommit", SchemaUpgrader.AddColumn),
    ];
}

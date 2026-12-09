namespace DevCraft.Core.Data;

/// <summary>
/// What schema version 13 (WI-132) adds: log sequence, length, iteration and resolution columns, the Feature and run
/// iteration, the run manifest fields, the RunResources table and two log indexes created after the backfill.
/// </summary>
internal static class SchemaV13
{
    public const string RunResourcesTable = "RunResources";
    public const string SequenceIndex = "IX_FeatureLogs_FeatureId_Sequence";
    public const string ResolvedIndex = "IX_FeatureLogs_FeatureId_ResolvedAt";

    /// <summary>Each column and the SQL that adds it for a provider (<c>provider, table, column</c>).</summary>
    public static readonly (string Table, string Name, Func<string, string, string, string> Add)[] Columns =
    [
        ("Features", "Iteration", SchemaUpgrader.AddIntColumn),
        ("FeatureLogs", "Sequence", SchemaUpgrader.AddBigIntColumnNotNull),
        ("FeatureLogs", "Iteration", SchemaUpgrader.AddIntColumn),
        ("FeatureLogs", "ContentLength", SchemaUpgrader.AddIntColumnNotNull),
        ("FeatureLogs", "ResolvedAt", SchemaUpgrader.AddDateColumn),
        ("FeatureLogs", "ResolvedBy", SchemaUpgrader.AddShortTextColumn),
        ("FeatureLogs", "ResolvedByRunId", SchemaUpgrader.AddGuidColumn),
        ("FeatureLogs", "ResolutionNote", SchemaUpgrader.AddColumn),
        ("FeatureLogs", "ResolutionHistory", SchemaUpgrader.AddColumn),
        ("AgentRuns", "Iteration", SchemaUpgrader.AddIntColumn),
        ("AgentRuns", "ManifestRequestedAt", SchemaUpgrader.AddDateColumn),
        ("AgentRuns", "CompletionRefusedAt", SchemaUpgrader.AddDateColumn),
    ];

    /// <summary>Indexes on existing tables, created after the data step has filled the sequences.</summary>
    public static readonly (string Name, string Table)[] Indexes =
    [
        (SequenceIndex, "FeatureLogs"),
        (ResolvedIndex, "FeatureLogs"),
    ];
}

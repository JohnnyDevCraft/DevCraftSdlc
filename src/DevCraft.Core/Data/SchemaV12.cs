namespace DevCraft.Core.Data;

/// <summary>
/// The columns schema version 12 (WI-133) adds to <c>Features</c>: the automatic resolution attempt count and the time
/// the attempt limit was last escalated (R5.1, R5.4, R7.2). Kept in one place so a later schema step merges cleanly.
/// </summary>
internal static class SchemaV12
{
    public const string Table = "Features";

    /// <summary>Each column and the SQL that adds it for a provider (<c>provider, table, column</c>).</summary>
    public static readonly (string Name, Func<string, string, string, string> Add)[] FeatureColumns =
    [
        ("ResolutionAttempts", SchemaUpgrader.AddIntColumn),
        ("ResolutionEscalatedAt", SchemaUpgrader.AddDateColumn),
    ];
}

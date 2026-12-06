namespace DevCraft.Core.Data;

/// <summary>
/// The columns schema version 10 (2.0.0-beta.13) adds to <c>AgentRuns</c>: the attended flag, the session identity and
/// the stop state (Spec R1.6, R4.6, R5.1). One list, used by the upgrade step and by the tests.
/// </summary>
internal static class SchemaV10
{
    public const string Table = "AgentRuns";

    /// <summary>Each column and the SQL that adds it for a provider (<c>provider, table, column</c>).</summary>
    public static readonly (string Name, Func<string, string, string, string> Add)[] AgentRunColumns =
    [
        ("Attended", SchemaUpgrader.AddBoolColumn),
        ("ProcessStartedAt", SchemaUpgrader.AddDateColumn),
        ("SessionId", SchemaUpgrader.AddIntColumn),
        ("TerminalId", SchemaUpgrader.AddColumn),
        ("WindowHandle", SchemaUpgrader.AddColumn),
        ("StopRequestedAt", SchemaUpgrader.AddDateColumn),
        ("StopForcedAt", SchemaUpgrader.AddDateColumn),
        ("EndReason", SchemaUpgrader.AddShortTextColumn),
    ];
}

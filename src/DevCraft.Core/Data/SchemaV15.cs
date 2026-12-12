namespace DevCraft.Core.Data;

/// <summary>
/// What schema version 15 (WI-145) adds: the project automatic merge switch, the verdict of a review run, the role of an
/// Agent, the merge state of each Feature and the commands of Build &amp; Test runs. Every default keeps the old behaviour:
/// switches off, no verdict, step agents.
/// </summary>
internal static class SchemaV15
{
    /// <summary>Each column and the SQL that adds it for a provider (<c>provider, table, column</c>).</summary>
    public static readonly (string Table, string Name, Func<string, string, string, string> Add)[] Columns =
    [
        ("Projects", "AutoMerge", SchemaUpgrader.AddBoolColumn),
        ("AgentRuns", "ReviewVerdict", SchemaUpgrader.AddShortTextColumn),
        ("Agents", "Role", (provider, table, column) => SchemaUpgrader.AddShortTextColumnNotNull(provider, table, column, "Step")),
    ];

    /// <summary>New tables, created from the EF model with their indexes.</summary>
    public static readonly string[] Tables = ["FeatureMergeStates", "ValidationCommands"];
}

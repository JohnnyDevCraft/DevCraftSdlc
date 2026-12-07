using DevCraft.Core.Workflow;

namespace DevCraft.Core.FeatureReads;

/// <summary>
/// Why a handoff entry is listed, from its columns only (WI-8 R6.3): <c>manager</c>, <c>review</c>, <c>block</c>,
/// <c>agent</c>, else <c>operator</c>. Display only: every non-Start entry after the boundary is listed whatever its reason.
/// </summary>
public static class HandoffReasons
{
    public const string Manager = "manager";
    public const string Review = "review";
    public const string Block = "block";
    public const string Agent = "agent";
    public const string Operator = "operator";

    internal static string Of(HandoffRow row) =>
        row.Origin == LogAuthor.ManagerOrigin ? Manager
        : row.ReviewAgentId is not null ? Review
        : row.Type == Domain.LogType.Block ? Block
        : row.AgentId is not null ? Agent
        : Operator;
}

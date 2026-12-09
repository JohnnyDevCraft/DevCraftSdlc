namespace DevCraft.Core.Workflow;

/// <summary>
/// Who wrote a Feature log entry (FE-6). Neither id set means the operator or DevCraft itself. <see cref="DisplayName"/>
/// is the name used in fixed log text ("… by the operator."), and <see cref="Origin"/> marks input that did not come from
/// this machine (WI-128 R33, D9); it is null for local input.
/// </summary>
public sealed record LogAuthor(Guid? AgentId = null, Guid? ReviewAgentId = null, string? ProcessId = null)
{
    /// <summary>The display name of the operator and of DevCraft itself.</summary>
    public const string OperatorName = "the operator";

    /// <summary>The origin of input queued on DevCraft Manager; fits the 32-character log origin.</summary>
    public const string ManagerOrigin = "Manager";

    public static readonly LogAuthor Operator = new();

    /// <summary>A request queued on DevCraft Manager and run here (WI-128 D9, A12).</summary>
    public static readonly LogAuthor Manager = new() { DisplayName = "Manager (remote)", Origin = ManagerOrigin };

    public string DisplayName { get; init; } = OperatorName;

    public string? Origin { get; init; }

    /// <summary>The agent run writing the entry, when one is; names the resolver and run-scoped warnings (WI-132 TASK-065). Not stored on the log.</summary>
    public Guid? RunId { get; init; }
}

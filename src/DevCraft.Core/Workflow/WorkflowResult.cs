namespace DevCraft.Core.Workflow;

public sealed record WorkflowResult(bool Ok, string? Error = null, string? Warning = null)
{
    public static readonly WorkflowResult Success = new(true);

    public static WorkflowResult Fail(string error) => new(false, error);

    public static WorkflowResult NeedsConfirmation(string warning) => new(false, null, warning);
}

/// <summary>Who wrote a Feature log entry (FE-6). Neither id set means the operator or DevCraft itself.</summary>
public sealed record LogAuthor(Guid? AgentId = null, Guid? ReviewAgentId = null, string? ProcessId = null)
{
    public static readonly LogAuthor Operator = new();
}

using DevCraft.Core.Workflow;

namespace DevCraft.Service.Operations;

/// <summary>What a shared operation did: the workflow result, or why it stopped before the rules ran.</summary>
public sealed record OperationResult(WorkflowResult Result, OperationFailure Failure = OperationFailure.None)
{
    public static OperationResult NotFound(string what) => new(WorkflowResult.Fail($"{what} not found."), OperationFailure.NotFound);

    public static OperationResult Invalid(string error) => new(WorkflowResult.Fail(error), OperationFailure.Invalid);

    public static OperationResult Forbidden(string error) => new(WorkflowResult.Fail(error), OperationFailure.Forbidden);
}

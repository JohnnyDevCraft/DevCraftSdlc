namespace DevCraft.Core.Workflow;

public sealed record WorkflowResult(bool Ok, string? Error = null, string? Warning = null)
{
    public static readonly WorkflowResult Success = new(true);

    /// <summary>Why <see cref="Warning"/> asks for confirmation; <see cref="Workflow.ConfirmationReasons.None"/> without a warning.</summary>
    public ConfirmationReasons ConfirmationReasons { get; init; }

    public static WorkflowResult Fail(string error) => new(false, error);

    /// <summary>A warning the caller must confirm. Without listed reasons it counts as <see cref="Workflow.ConfirmationReasons.Other"/>.</summary>
    public static WorkflowResult NeedsConfirmation(string warning, ConfirmationReasons reasons = ConfirmationReasons.Other) =>
        new(false, null, warning) { ConfirmationReasons = reasons };
}

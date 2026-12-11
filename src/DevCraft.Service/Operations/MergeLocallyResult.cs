using DevCraft.Core.Git;

namespace DevCraft.Service.Operations;

/// <summary>Merge Locally or Recheck through the operations layer: a refusal before Git (not found, Manager) or the Core outcome.</summary>
public sealed record MergeLocallyResult(OperationFailure Failure, LocalMergeOutcome? Outcome, string? Error = null)
{
    public static MergeLocallyResult From(LocalMergeOutcome outcome) =>
        new(outcome.Kind == LocalMergeOutcomeKind.NotFound ? OperationFailure.NotFound : OperationFailure.None, outcome, outcome.Kind == LocalMergeOutcomeKind.NotFound ? outcome.Message : null);
}

using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Board;

/// <summary>
/// Which actions a Feature offers, ported exactly from <c>availableActions</c> in the UI's
/// <c>features/board/feature-actions.service.ts</c> (Beta 12 TASK-021, R2.6). Pure: no I/O. Both are checked against
/// <c>tests/fixtures/feature-action-eligibility.json</c> (WI-143 R3.5). Launch actions are offered whenever a copy is
/// recorded, in any status; the service says why one cannot open.
/// </summary>
public static class FeatureActionEligibility
{
    public static IReadOnlyList<FeatureAction> Available(FeatureCard card) => Available(ActionableFeature.From(card));

    public static IReadOnlyList<FeatureAction> Available(ActionableFeature card)
    {
        List<FeatureAction> actions = [];
        bool open = card.Status != FeatureStatus.Complete && card.Status != FeatureStatus.Canceled;
        if (card.WaitingForOperator && !card.IsActive && open)
        {
            actions.Add(FeatureAction.Run);
        }

        if (card.Status == FeatureStatus.Blocked)
        {
            actions.Add(FeatureAction.Unblock);
        }

        if (card.Status == FeatureStatus.Approval)
        {
            actions.AddRange([FeatureAction.Complete, FeatureAction.Return]);
        }

        if (card.Status == FeatureStatus.Approval && card.CanMergeLocally)
        {
            actions.Add(FeatureAction.MergeLocally);
        }

        if (card.Status == FeatureStatus.Implementation)
        {
            actions.AddRange([FeatureAction.MoveToApproval, FeatureAction.MoveToComplete]);
        }

        if (open)
        {
            actions.Add(FeatureAction.Cancel);
        }

        if (!string.IsNullOrEmpty(card.WorkingCopy) && !card.IsActive)
        {
            actions.Add(FeatureAction.Release);
        }

        if (!string.IsNullOrEmpty(card.WorkingCopy))
        {
            actions.AddRange([FeatureAction.OpenInVsCode, FeatureAction.OpenInTerminal]);
        }

        return actions;
    }

    /// <summary>
    /// Make safe and release is offered only after Release was refused with a 409 error and the Feature has a branch
    /// (the UI's <c>release</c> flow).
    /// </summary>
    public static bool OffersMakeSafe(ApiResult releaseResult, string? branch) =>
        releaseResult.Kind == ApiResultKind.Refused
        && releaseResult.StatusCode == 409
        && !string.IsNullOrWhiteSpace(releaseResult.Message)
        && !string.IsNullOrWhiteSpace(branch);

    /// <summary>The button label the UI's feature card shows for the action.</summary>
    public static string Label(FeatureAction action) => action switch
    {
        FeatureAction.Run => "Run",
        FeatureAction.Unblock => "Unblock",
        FeatureAction.Complete => "Complete",
        FeatureAction.Return => "Return to Implementation",
        FeatureAction.MoveToApproval => "Move to Approval",
        FeatureAction.MoveToComplete => "Move to Complete",
        FeatureAction.Cancel => "Cancel",
        FeatureAction.Release => "Release working copy",
        FeatureAction.MergeLocally => "Merge Locally",
        FeatureAction.OpenInVsCode => "Open in VS Code",
        FeatureAction.OpenInTerminal => "Open in Terminal",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };
}

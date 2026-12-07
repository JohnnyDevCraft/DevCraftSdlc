using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.ManagerSync.Directives;

/// <summary>
/// What each directive type does here (TASK-122, Research T8): every type calls the shared operation the local API uses
/// (R27), with the remote-only rules on top (R29a, R29b, R33, R33a, A9, A14). Local rules that refuse are reported as
/// <c>Rejected</c> with their text. No directive can run a command or pass <c>confirmed = true</c> to skip a merge check.
/// </summary>
public sealed class ManagerDirectiveRules(FeatureOperations features, WorkItemOperations workItems, IDbContextFactory<DevCraftDbContext> factory)
{
    /// <summary>The reasons a remote MoveFeature may confirm on the operator's behalf: a plain move (R29b, A14).</summary>
    private const ConfirmationReasons PlainMove = ConfirmationReasons.MoveItself | ConfirmationReasons.SkipsApproval;

    /// <summary>
    /// A plain move to Approval also covers a missing pull request: on the first pass through Implementation none exists
    /// yet and no work is lost (R29a, R29b). A missing pull request still blocks Complete.
    /// </summary>
    private const ConfirmationReasons PlainMoveToApproval = PlainMove | ConfirmationReasons.PullRequestMissing;

    /// <summary>The error must be at least this much older than the directive to be dismissed (timestamps have second precision, A9).</summary>
    private static readonly TimeSpan ErrorMargin = TimeSpan.FromSeconds(5);

    /// <summary>Runs <paramref name="directive"/> on <paramref name="target"/>; the pre-checks have already passed.</summary>
    public async Task<ManagerDirectiveVerdict> ApplyAsync(
        ManagerSyncDirective directive,
        ManagerDirectiveTarget target,
        ManagerServerClock serverClock,
        OperationContext context,
        CancellationToken cancellationToken)
    {
        var type = directive.Type;
        var id = target.Id;
        return type switch
        {
            ManagerDirectiveTypes.MarkWorkItemReady => Verdict(type, await workItems.MarkReadyAsync(id, context, cancellationToken)),
            ManagerDirectiveTypes.RerunWorkItemInit => Verdict(type, await workItems.RerunInitAsync(id, context, cancellationToken)),
            ManagerDirectiveTypes.DismissWorkItemError => await DismissErrorAsync(directive, id, serverClock, context, cancellationToken),
            ManagerDirectiveTypes.RunFeature => Verdict(type, await features.RunAsync(id, context, cancellationToken)),
            ManagerDirectiveTypes.UnblockFeature => Verdict(type, await features.UnblockAsync(id, directive.Instructions, context, cancellationToken)),
            ManagerDirectiveTypes.AddFeatureComment => await CommentAsync(directive, id, context, cancellationToken),
            ManagerDirectiveTypes.ReturnFeature => await ReturnAsync(directive, id, context, cancellationToken),
            ManagerDirectiveTypes.MoveFeature => await MoveAsync(directive, id, context, cancellationToken),
            ManagerDirectiveTypes.CompleteFeature => Verdict(type, await features.CompleteAsync(id, confirmed: false, context, cancellationToken)),
            ManagerDirectiveTypes.ProvideInstructions => target.IsFeature
                ? await CommentAsync(directive, id, context, cancellationToken)
                : ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.WorkItemInstructions),
            _ => ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.UnknownType(type)),
        };
    }

    private async Task<ManagerDirectiveVerdict> CommentAsync(ManagerSyncDirective directive, Guid featureId, OperationContext context, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(directive.Instructions)
            ? ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.InstructionsRequired(directive.Type))
            : Verdict(directive.Type, await features.CommentAsync(featureId, directive.Instructions, context, cancellationToken));

    /// <summary>Approval to Implementation only, with a non-empty comment (R29a).</summary>
    private async Task<ManagerDirectiveVerdict> ReturnAsync(ManagerSyncDirective directive, Guid featureId, OperationContext context, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(directive.TargetStatus)
            && !string.Equals(directive.TargetStatus, nameof(FeatureStatus.Implementation), StringComparison.OrdinalIgnoreCase))
        {
            return ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.NotAllowedTarget(ManagerDirectiveMessages.ReturnTransition, directive.TargetStatus));
        }

        if (string.IsNullOrWhiteSpace(directive.Instructions))
        {
            return ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.InstructionsRequired(directive.Type));
        }

        return Verdict(directive.Type, await features.ReturnAsync(featureId, directive.Instructions, context, cancellationToken));
    }

    /// <summary>
    /// Implementation to Approval or Complete only (R29a). Asked unconfirmed first, which runs the merge check; confirmed on
    /// the operator's behalf only for a plain move, so a run that would be stopped, or a pull request that is not merged or
    /// (for Complete) missing, is rejected with the warning (R29b, A14).
    /// </summary>
    private async Task<ManagerDirectiveVerdict> MoveAsync(ManagerSyncDirective directive, Guid featureId, OperationContext context, CancellationToken cancellationToken)
    {
        // By name only: Enum.TryParse would also accept a number such as "6".
        FeatureStatus? to = Enum.GetValues<FeatureStatus>()
            .Where(s => string.Equals(s.ToString(), directive.TargetStatus, StringComparison.OrdinalIgnoreCase))
            .Select(s => (FeatureStatus?)s)
            .FirstOrDefault();
        if (to is not (FeatureStatus.Approval or FeatureStatus.Complete))
        {
            return ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.NotAllowedTarget(ManagerDirectiveMessages.MoveTransition, directive.TargetStatus));
        }

        var asked = await features.MoveAsync(featureId, to, confirmed: false, context, cancellationToken);
        if (asked.Result.Warning is not { } warning)
        {
            return Verdict(directive.Type, asked);
        }

        var allowed = to == FeatureStatus.Approval ? PlainMoveToApproval : PlainMove;
        if ((asked.Result.ConfirmationReasons & ~allowed) != ConfirmationReasons.None)
        {
            return ManagerDirectiveVerdict.Rejected(warning);
        }

        return Verdict(directive.Type, await features.MoveAsync(featureId, to, confirmed: true, context, cancellationToken));
    }

    /// <summary>
    /// Dismisses the current error only when it is older than the directive by more than the margin, with Manager's
    /// <c>created_at</c> converted to the local clock (R28, A9). Anything uncertain keeps the error.
    /// </summary>
    private async Task<ManagerDirectiveVerdict> DismissErrorAsync(
        ManagerSyncDirective directive,
        Guid workItemId,
        ManagerServerClock serverClock,
        OperationContext context,
        CancellationToken cancellationToken)
    {
        WorkItem? item;
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            item = await db.WorkItems.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workItemId, cancellationToken);
        }

        if (item is null || item.LastError is null || item.LastErrorDismissed)
        {
            return ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.NoErrorToDismiss);
        }

        if (item.LastErrorAt is not { } raisedAt || directive.CreatedAt is not { } createdAt)
        {
            return ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.ErrorTimeUnknown);
        }

        var queuedAt = serverClock.ToLocalUtc(createdAt);
        if (DateTime.SpecifyKind(raisedAt, DateTimeKind.Utc) > queuedAt - ErrorMargin)
        {
            return ManagerDirectiveVerdict.Rejected(ManagerDirectiveMessages.ErrorNewerThanDirective);
        }

        return Verdict(directive.Type, await workItems.DismissErrorAsync(workItemId, raisedAt, context, cancellationToken));
    }

    private static ManagerDirectiveVerdict Verdict(string type, OperationResult result) =>
        result.Result.Ok
            ? ManagerDirectiveVerdict.Completed(ManagerDirectiveMessages.Applied(type))
            : ManagerDirectiveVerdict.Rejected(result.Result.Error ?? result.Result.Warning ?? ManagerDirectiveMessages.Failed(type));
}

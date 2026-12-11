using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Board;

/// <summary>
/// The dialog flow behind each card action, with the texts copied from the UI's <c>FeatureActionsService</c>
/// (Beta 12 TASK-025, R2.6, R2.8). Confirmable calls go through <see cref="IDevCraftApiClient.SendConfirmedAsync"/>;
/// Complete is always sent unconfirmed first. Returns true when the action went through.
/// </summary>
public sealed class FeatureActionRunner(CliSession session)
{
    public bool Perform(FeatureAction action, FeatureCard card) => Perform(action, ActionableFeature.From(card));

    /// <summary>Runs one action. Launches change nothing and return false; the caller reloads only on true.</summary>
    public bool Perform(FeatureAction action, ActionableFeature card) => action switch
    {
        FeatureAction.Run => Run(card),
        FeatureAction.Unblock => Unblock(card),
        FeatureAction.Return => Return(card),
        FeatureAction.Complete => Complete(card),
        FeatureAction.MoveToApproval => Move(card, FeatureStatus.Approval),
        FeatureAction.MoveToComplete => Move(card, FeatureStatus.Complete),
        FeatureAction.Cancel => Cancel(card),
        FeatureAction.Release => Release(new ReleasableFeature(card.Id, card.Name, card.Branch, card.WorkingCopy)),
        FeatureAction.OpenInVsCode => new FeatureLauncher(session).Launch(card.Id, card.Name, Core.Launching.LaunchTarget.VsCode),
        FeatureAction.OpenInTerminal => new FeatureLauncher(session).Launch(card.Id, card.Name, Core.Launching.LaunchTarget.Terminal),
        FeatureAction.MergeLocally => MergeLocally(card),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };

    /// <summary>
    /// Merge Locally (WI-143 R10.2), as the UI does it: the unconfirmed call returns the service's preview, the operator
    /// confirms it, and the confirmed call names the previewed commit so a branch that moved in between is refused.
    /// </summary>
    private bool MergeLocally(ActionableFeature card)
    {
        var first = session.Call(ct => session.Client.MergeLocallyAsync(card.Id, new MergeLocallyRequest(false), ct));
        if (first.Value is not { Outcome: "Preview", Preview: { } preview })
        {
            return ReportMerge(first);
        }

        if (!session.Confirm(MergePreviewText(card.Name, preview)))
        {
            session.Console.WriteStatus("Nothing was merged.");
            return false;
        }

        return ReportMerge(session.Call(ct => session.Client.MergeLocallyAsync(card.Id, new MergeLocallyRequest(true, preview.Tip), ct)));
    }

    /// <summary>Re-reads the repository; a merge made by hand is recorded (WI-143 R10.7).</summary>
    public bool RecheckMerge(Guid featureId) =>
        ReportMerge(session.Call(ct => session.Client.RecheckLocalMergeAsync(featureId, ct)));

    public static string MergePreviewText(string name, MergeLocallyPreview preview) =>
        $"Merge \"{name}\" locally?\n\nRepository: {preview.Repository}\nBranch: {preview.FeatureBranch}\nInto: {preview.BaseBranch}\n" +
        $"Reviewed commit: {preview.ReviewedCommit ?? preview.Tip}\nMethod: {preview.Method} {preview.FeatureBranch}\n\n" +
        "The branch is kept. A successful merge completes the Feature.";

    /// <summary>The service's own sentence for every outcome, with the conflicting paths when there are any.</summary>
    private bool ReportMerge(ApiResult<MergeLocallyResponse> result)
    {
        if (result.Value is not { } answer)
        {
            session.Report(result);
            return result.IsSuccess;
        }

        session.Console.WriteStatus(answer.Message);
        return answer.Ok;
    }

    public static string ReleaseText(ReleasableFeature card) =>
        $"Release the working copy {card.WorkingCopy ?? ""} from \"{card.Name}\"? No git command runs; the Feature gets a copy again when work resumes.";

    public static string MakeSafeText(string error, ReleasableFeature card) =>
        $"{error}\n\nMake safe and release runs in the copy:\n" +
        $"git add -A\ngit commit -m \"<Work Item> {card.Name}: work in progress, released by DevCraft\"\n" +
        $"git push -u origin {card.Branch}\ngit switch <base branch>\n\nThen the copy is released.";

    private bool Run(ActionableFeature card)
    {
        ApiResult result = session.Call(ct => session.Client.RunFeatureAsync(card.Id, ct));
        session.Report(result, $"Run requested for {card.Name}.");
        return result.IsSuccess;
    }

    private bool Unblock(ActionableFeature card)
    {
        TextEditResult comment = session.Console.EditText(
            new TextEditOptions($"Unblock \"{card.Name}\". Add an optional comment for the agent.", ""));
        if (!comment.Saved)
        {
            return false;
        }

        string? text = comment.Text.Trim().Length == 0 ? null : comment.Text.Trim();
        ApiResult result = session.Call(ct => session.Client.UnblockFeatureAsync(card.Id, text, ct));
        session.Report(result, $"{card.Name} unblocked.");
        return result.IsSuccess;
    }

    private bool Return(ActionableFeature card)
    {
        TextEditResult comment = session.Console.EditText(
            new TextEditOptions($"Return \"{card.Name}\" to Implementation. Tell the agent what to change.", ""));
        if (!comment.Saved)
        {
            return false;
        }

        if (comment.Text.Trim().Length == 0)
        {
            session.Console.WriteStatus("A comment is required to return a Feature; nothing was sent.");
            return false;
        }

        ApiResult result = session.Call(ct => session.Client.ReturnFeatureAsync(card.Id, comment.Text.Trim(), ct));
        session.Report(result, $"{card.Name} returned to Implementation.");
        return result.IsSuccess;
    }

    private bool Complete(ActionableFeature card)
    {
        ApiResult result = session.Call(ct => session.Client.CompleteFeatureAsync(
            card.Id, warning => session.Confirm($"{warning}\n\nComplete \"{card.Name}\" anyway?"), ct));
        session.Report(result, $"{card.Name} completed.");
        return result.IsSuccess;
    }

    private bool Move(ActionableFeature card, FeatureStatus target)
    {
        ApiResult result = session.Call(ct => session.Client.MoveFeatureAsync(card.Id, target, warning => session.Confirm(warning), ct));
        session.Report(result, $"{card.Name} moved to {target}.");
        return result.IsSuccess;
    }

    private bool Cancel(ActionableFeature card)
    {
        if (!session.Confirm($"Cancel \"{card.Name}\"? Any running agent is stopped."))
        {
            return false;
        }

        ApiResult result = session.Call(ct => session.Client.CancelFeatureAsync(card.Id, ct));
        session.Report(result, $"{card.Name} canceled.");
        return result.IsSuccess;
    }

    /// <summary>
    /// The UI's Release working copy: confirm, release, and only after a 409 refusal for a Feature with a non-blank
    /// branch offer Make safe and release. Shared by the Board and the Work Item detail screen (review S13).
    /// </summary>
    public bool Release(ReleasableFeature card)
    {
        if (!session.Confirm(ReleaseText(card)))
        {
            return false;
        }

        ApiResult released = session.Call(ct => session.Client.ReleaseCopyAsync(card.Id, ct));
        if (released.IsSuccess || !FeatureActionEligibility.OffersMakeSafe(released, card.Branch))
        {
            session.Report(released, $"Working copy released from {card.Name}.");
            return released.IsSuccess;
        }

        if (!session.Confirm(MakeSafeText(released.Message!, card)))
        {
            return false;
        }

        // The work was pushed and released, but the copy could not return to its base branch: the warning says so.
        ApiResult safe = session.Call(ct => session.Client.MakeSafeReleaseAsync(card.Id, ct));
        session.Report(safe, $"Working copy made safe and released from {card.Name}.");
        return safe.IsSuccess;
    }
}

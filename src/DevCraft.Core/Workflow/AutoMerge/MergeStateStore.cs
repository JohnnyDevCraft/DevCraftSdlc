using DevCraft.Core.Data;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Workflow.AutoMerge;

/// <summary>
/// Keeps one <see cref="FeatureMergeState"/> per Feature in Approval (WI-145 R39, R44). A Feature log entry is written only
/// when the reason changes, resolved when written, so status notices never become required reading.
/// </summary>
public sealed class MergeStateStore(DevCraftDbContext db, IClock clock)
{
    /// <summary>The Feature's row, created when missing. The caller saves.</summary>
    public FeatureMergeState StateOf(Feature feature)
    {
        var state = Find(db, feature.Id);
        if (state is null)
        {
            state = new FeatureMergeState { FeatureId = feature.Id };
            db.FeatureMergeStates.Add(state);
        }

        return state;
    }

    public static FeatureMergeState? Find(DevCraftDbContext db, Guid featureId) => db.FeatureMergeStates.Find(featureId);

    /// <summary>Saves the decision; true when its reason is new, which is also when the log entry is written.</summary>
    public bool Record(Feature feature, AutoMergeDecision decision)
    {
        var state = StateOf(feature);
        var changed = state.ReasonCode != decision.Reason.Code || state.Status != decision.Status;
        state.Status = decision.Status;
        state.ReasonCode = decision.Reason.Code;
        state.ReasonText = decision.Reason.Text;
        if (changed)
        {
            new FeatureWorkflow(db, clock).AddLog(feature, LogType.Comment, feature.Status,
                $"Automatic merge: {decision.Reason.Text}", LogAuthor.DevCraft, systemResolved: true);
        }

        db.SaveChanges();
        return changed;
    }

    /// <summary>
    /// What a status change does to the row (P11): completion after a merge keeps it with its evidence, every other way out
    /// of Approval clears it, so coming back starts a new cycle. The caller saves.
    /// </summary>
    public static void LeaveApproval(DevCraftDbContext db, Guid featureId, bool merged, bool byDevCraft)
    {
        if (Find(db, featureId) is not { } state)
        {
            return;
        }

        if (!merged)
        {
            db.FeatureMergeStates.Remove(state);
            return;
        }

        var reason = AutoMergeReasons.Merged(byDevCraft);
        state.Status = reason.Status;
        state.ReasonCode = reason.Code;
        state.ReasonText = reason.Text;
        state.NextPollAt = null;
    }
}

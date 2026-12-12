using System.Text.Json;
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

    /// <summary>
    /// Records who must approve and logs a change by name, once (R10). The first record of a cycle has nothing to compare with.
    /// </summary>
    public void RecordReviewers(Feature feature, IReadOnlyList<ReviewerState> reviewers)
    {
        var state = StateOf(feature);
        List<RequiredReviewer> now = [.. reviewers.Select(r => new RequiredReviewer(r.Id, r.Name))];
        var json = JsonSerializer.Serialize(now);
        if (state.RequiredReviewers == json)
        {
            return;
        }

        if (state.RequiredReviewers is { } stored)
        {
            var before = JsonSerializer.Deserialize<List<RequiredReviewer>>(stored) ?? [];
            List<string> changes = [];
            AddChange(changes, "added", now.ExceptBy(before.Select(r => r.Id), r => r.Id));
            AddChange(changes, "removed", before.ExceptBy(now.Select(r => r.Id), r => r.Id));
            if (changes.Count > 0)
            {
                new FeatureWorkflow(db, clock).AddLog(feature, LogType.Comment, feature.Status,
                    $"Required reviewers changed: {string.Join("; ", changes)}.", LogAuthor.DevCraft, systemResolved: true);
            }
        }

        state.RequiredReviewers = json;
        db.SaveChanges();
    }

    private static void AddChange(List<string> changes, string verb, IEnumerable<RequiredReviewer> reviewers)
    {
        var names = string.Join(", ", reviewers.Select(r => r.Name).Order(StringComparer.Ordinal));
        if (names.Length > 0)
        {
            changes.Add($"{verb} {names}");
        }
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
        state.NeedsPerson = decision.Reason.NeedsPerson;
        if (changed)
        {
            new FeatureWorkflow(db, clock).AddLog(feature, LogType.Comment, feature.Status,
                $"Automatic merge: {decision.Reason.Text}", LogAuthor.DevCraft, systemResolved: true);
        }

        db.SaveChanges();
        return changed;
    }

    /// <summary>Forgets a refused or unknown merge request, so the same commit may be tried again (R49). The caller saves.</summary>
    public static void ClearStop(FeatureMergeState state)
    {
        state.ExpectedHead = null;
        state.RequestedAt = null;
        state.RequestOutcome = null;
        state.RequestError = null;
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
        state.NeedsPerson = false;
        state.NextPollAt = null;
    }
}

using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Api.Contracts;

/// <summary>The latest Build &amp; Test run of a local-only Feature, as both clients show it, also after completion (WI-145 R42).</summary>
/// <param name="Passed">DevCraft's decision; null while the run is open.</param>
/// <param name="Reason">Why it failed.</param>
/// <param name="TestsPassed">A count the agent reported; DevCraft did not check it.</param>
public sealed record ValidationView(
    string Head, string BaseBranch, string BaseCommit, bool? Passed, string? Reason, int? TestsPassed, int? TestsFailed, IReadOnlyList<ValidationCommandView> Commands)
{
    public static ValidationView? Of(DevCraftDbContext db, Feature feature, DateTime now) =>
        ValidationRuns.Latest(db, feature) is not { } latest
            ? null
            : new ValidationView(latest.Payload.Head, latest.Payload.BaseBranch, latest.Payload.BaseCommit, latest.Payload.Passed, latest.Payload.Reason,
                latest.Payload.TestsPassed, latest.Payload.TestsFailed,
                db.ValidationCommands.Where(c => c.RunId == latest.Run.Id).OrderBy(c => c.StartedAt).AsEnumerable().Select(c => ValidationCommandView.Of(c, now)).ToList());
}

using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Workflow;

/// <summary>Feature status rules (CL-020, CL-028, CL-032, AU-4, AU-26). Each call saves its changes.</summary>
public sealed class FeatureWorkflow(DevCraftDbContext db, IClock clock)
{
    private readonly WorkItemWorkflow _workItems = new(db, clock);

    public WorkflowResult Advance(Guid featureId, LogAuthor author, string? content)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        var next = FeatureLifecycle.NextAfter(feature.Status);
        if (next is null)
        {
            return WorkflowResult.Fail(feature.Status == FeatureStatus.Implementation
                ? "Implementation completes through pull request creation."
                : $"A Feature in {feature.Status} cannot be advanced.");
        }

        AddLog(feature, LogType.Complete, feature.Status, content, author);
        SetStatus(feature, next.Value);
        Save(feature);
        return WorkflowResult.Success;
    }

    /// <summary>Moves an Implementation Feature to Approval once its pull request exists (AU-10, AU-24).</summary>
    public WorkflowResult MoveToApproval(Guid featureId, string pullRequestUrl, LogAuthor author)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Implementation)
        {
            return WorkflowResult.Fail("Only an Implementation Feature can move to Approval.");
        }

        feature.PullRequestUrl = pullRequestUrl;
        AddLog(feature, LogType.Complete, FeatureStatus.Implementation, $"Pull request: {pullRequestUrl}", author);
        SetStatus(feature, FeatureStatus.Approval);
        Save(feature);
        return WorkflowResult.Success;
    }

    public WorkflowResult Block(Guid featureId, LogAuthor author, string comment)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        if (!FeatureLifecycle.IsOpen(feature.Status) || feature.Status == FeatureStatus.Blocked)
        {
            return WorkflowResult.Fail($"A Feature in {feature.Status} cannot be blocked.");
        }

        AddLog(feature, LogType.Block, feature.Status, comment, author);
        SetStatus(feature, FeatureStatus.Blocked);
        Save(feature);
        return WorkflowResult.Success;
    }

    /// <summary>Adds a comment entry without changing status.</summary>
    public WorkflowResult Comment(Guid featureId, LogAuthor author, string content)
    {
        var feature = Load(featureId);
        if (feature is null)
        {
            return WorkflowResult.Fail("Feature not found.");
        }

        AddLog(feature, LogType.Comment, feature.Status, content, author);
        db.SaveChanges();
        return WorkflowResult.Success;
    }

    /// <summary>Returns a blocked Feature to the status recorded on its latest Block entry (CL-028).</summary>
    public WorkflowResult Unblock(Guid featureId, string? comment)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Blocked)
        {
            return WorkflowResult.Fail("Only a blocked Feature can be unblocked.");
        }

        var block = LatestBlock(feature.Id);
        if (block is null)
        {
            return WorkflowResult.Fail("No block entry was found in the Feature log.");
        }

        if (!string.IsNullOrWhiteSpace(comment))
        {
            AddLog(feature, LogType.Comment, FeatureStatus.Blocked, comment, LogAuthor.Operator);
        }

        SetStatus(feature, block.Status);
        Save(feature);
        return WorkflowResult.Success;
    }

    public FeatureLog? LatestBlock(Guid featureId) =>
        db.FeatureLogs.Where(l => l.FeatureId == featureId && l.Type == LogType.Block)
            .OrderByDescending(l => l.LogDate)
            .FirstOrDefault();

    public WorkflowResult CompleteFromApproval(Guid featureId, bool pullRequestMerged, bool confirmed)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Approval)
        {
            return WorkflowResult.Fail("Only a Feature in Approval can be completed.");
        }

        if (!pullRequestMerged && !confirmed)
        {
            return WorkflowResult.NeedsConfirmation("The pull request is not merged. Complete anyway?");
        }

        AddLog(feature, LogType.Complete, FeatureStatus.Approval, pullRequestMerged ? null : "Completed with an unmerged pull request.", LogAuthor.Operator);
        SetStatus(feature, FeatureStatus.Complete);
        feature.CompleteDate = clock.UtcNow;
        MarkCopyForCleanup(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    public WorkflowResult ReturnToImplementation(Guid featureId, string comment)
    {
        var feature = Load(featureId);
        if (feature is null || feature.Status != FeatureStatus.Approval)
        {
            return WorkflowResult.Fail("Only a Feature in Approval can be returned to Implementation.");
        }

        if (string.IsNullOrWhiteSpace(comment))
        {
            return WorkflowResult.Fail("A comment is required.");
        }

        AddLog(feature, LogType.Comment, FeatureStatus.Approval, comment, LogAuthor.Operator);
        SetStatus(feature, FeatureStatus.Implementation);
        Save(feature);
        return WorkflowResult.Success;
    }

    public WorkflowResult Cancel(Guid featureId)
    {
        var feature = Load(featureId);
        if (feature is null || !FeatureLifecycle.IsOpen(feature.Status))
        {
            return WorkflowResult.Fail("Only an open Feature can be canceled.");
        }

        CancelLoaded(feature);
        Save(feature);
        return WorkflowResult.Success;
    }

    internal void CancelLoaded(Feature feature)
    {
        AddLog(feature, LogType.Comment, feature.Status, "Canceled by the operator.", LogAuthor.Operator);
        SetStatus(feature, FeatureStatus.Canceled);
        feature.IsActive = false;
        feature.RunRequested = false;
    }

    /// <summary>Adds a log entry whose date is strictly after the Feature's previous entry, so order is stable.</summary>
    public FeatureLog AddLog(Feature feature, LogType type, FeatureStatus status, string? content, LogAuthor author)
    {
        var now = clock.UtcNow;
        var last = db.FeatureLogs.Local.Where(l => l.FeatureId == feature.Id).Select(l => l.LogDate)
            .Concat(db.FeatureLogs.Where(l => l.FeatureId == feature.Id).Select(l => l.LogDate))
            .Max();
        if (last is not null && now <= last.Value)
        {
            now = last.Value.AddTicks(1);
        }

        var log = new FeatureLog
        {
            FeatureId = feature.Id,
            Type = type,
            Status = status,
            Content = content,
            LogDate = now,
            AgentId = author.AgentId,
            ReviewAgentId = author.ReviewAgentId,
            AgentProcessId = author.ProcessId,
        };
        db.FeatureLogs.Add(log);
        return log;
    }

    /// <summary>
    /// Marks the completing Feature's copy for recycling (D5), unless another open Feature still uses that copy: the last
    /// one to complete marks it (D15). Saved with the status change.
    /// </summary>
    private void MarkCopyForCleanup(Feature feature)
    {
        if (feature.RepoId is not Guid repoId)
        {
            return;
        }

        var shared = db.Features.Any(f => f.Id != feature.Id && f.RepoId == repoId
                                          && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled);
        if (shared)
        {
            return;
        }

        var repo = db.Repos.Single(r => r.Id == repoId);
        Automation.RepoCleanup.MarkPending(repo, feature.Id, clock.UtcNow);
    }

    private void SetStatus(Feature feature, FeatureStatus status)
    {
        feature.Status = status;
        feature.StatusChangedAt = clock.UtcNow;
    }

    private Feature? Load(Guid id) => db.Features.FirstOrDefault(f => f.Id == id);

    private void Save(Feature feature)
    {
        db.SaveChanges();
        _workItems.RollUp(feature.WorkItemId);
    }
}

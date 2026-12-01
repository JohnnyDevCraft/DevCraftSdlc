using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Automation;

public sealed record WorkInitProject(Guid ProjectId, bool Writes);

public sealed record WorkInitFeature(Guid ProjectId, string Name, string? Description, string? Spec);

/// <summary>What the Work Init agent reports (CL-036 steps 1 to 3).</summary>
public sealed record WorkInitResult(
    string? Dossier,
    string? Description,
    string? ReproSteps,
    string? AcceptanceCriteria,
    IReadOnlyList<WorkInitProject> Projects,
    IReadOnlyList<WorkInitFeature> Features);

/// <summary>A Work Init plan kept on the Work Item until a Repo Group is available (RG-16).</summary>
public sealed record WorkInitPlan(IReadOnlyList<WorkInitProject> Projects, IReadOnlyList<WorkInitFeature> Features)
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(this, Json);

    public static WorkInitPlan? FromJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : System.Text.Json.JsonSerializer.Deserialize<WorkInitPlan>(json, Json);
}

public sealed record ImportResult(
    string? ExternalId,
    string? ExternalUrl,
    string? Title,
    string? Description,
    string? AcceptanceCriteria,
    string? ReproSteps,
    string? Dossier);

/// <summary>What an agent reports back about its run through the Local DevCraft API (AU-4, AU-9, AU-12).</summary>
public sealed class AgentRunReporter(DevCraftDbContext db, IClock clock)
{
    private readonly FeatureWorkflow _features = new(db, clock);

    public WorkflowResult Complete(Guid runId, string? comment)
    {
        var (run, error) = OpenFeatureRun(runId, AgentRunKind.StepAgent);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        if (run.Status == FeatureStatus.Implementation)
        {
            return WorkflowResult.Fail("Implementation runs report with complete-implementation.");
        }

        var result = _features.Advance(run.FeatureId!.Value, AuthorOf(run), comment);
        if (result.Ok)
        {
            MarkReported(run, AgentRunOutcome.Completed);
        }

        return result;
    }

    public WorkflowResult CompleteImplementation(Guid runId, string prTitle, string prDescription, string? branch)
    {
        var (run, error) = OpenFeatureRun(runId, AgentRunKind.StepAgent);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        if (run.Status != FeatureStatus.Implementation)
        {
            return WorkflowResult.Fail("complete-implementation is only for Implementation runs.");
        }

        if (string.IsNullOrWhiteSpace(prTitle) || string.IsNullOrWhiteSpace(prDescription))
        {
            return WorkflowResult.Fail("prTitle and prDescription are required.");
        }

        var feature = db.Features.Single(f => f.Id == run.FeatureId);
        if (!string.IsNullOrWhiteSpace(branch))
        {
            feature.Branch = branch.Trim();
        }

        var doc = db.FeatureDocs.FirstOrDefault(d => d.FeatureId == feature.Id && d.Type == FileType.PRDossier);
        if (doc is null)
        {
            doc = new FeatureDoc { FeatureId = feature.Id, Type = FileType.PRDossier };
            db.FeatureDocs.Add(doc);
        }

        doc.Contents = PrDossier.Format(prTitle.Trim(), prDescription.Trim());
        _features.AddLog(feature, LogType.Comment, FeatureStatus.Implementation, $"Implementation finished. Pull request title: {prTitle.Trim()}", AuthorOf(run));
        MarkReported(run, AgentRunOutcome.Completed);
        return WorkflowResult.Success;
    }

    public WorkflowResult Block(Guid runId, string comment)
    {
        var (run, error) = OpenFeatureRun(runId, null);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        var result = _features.Block(run.FeatureId!.Value, AuthorOf(run), comment);
        if (result.Ok)
        {
            MarkReported(run, AgentRunOutcome.Blocked);
        }

        return result;
    }

    /// <summary>A comment; for review and Blocked runs this is their report.</summary>
    public WorkflowResult Comment(Guid runId, string content)
    {
        var (run, error) = OpenFeatureRun(runId, null);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        var result = _features.Comment(run.FeatureId!.Value, AuthorOf(run), content);
        if (result.Ok && run.Kind is AgentRunKind.Review or AgentRunKind.Blocked)
        {
            MarkReported(run, AgentRunOutcome.Completed);
        }

        return result;
    }

    /// <summary>The Blocked agent resolved the block.</summary>
    public WorkflowResult Unblock(Guid runId, string comment)
    {
        var (run, error) = OpenFeatureRun(runId, AgentRunKind.Blocked);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        _features.Comment(run.FeatureId!.Value, AuthorOf(run), comment);
        var result = _features.Unblock(run.FeatureId!.Value, null);
        if (result.Ok)
        {
            MarkReported(run, AgentRunOutcome.Completed);
        }

        return result;
    }

    /// <summary>
    /// Stores what the Work Init agent found: the dossier and fields on the Work Item, and the Feature plan, which DevCraft
    /// assigns to an available Repo Group on its next pass (CL-036 steps 4 to 6).
    /// </summary>
    public WorkflowResult CompleteWorkInit(Guid runId, WorkInitResult result)
    {
        var run = db.AgentRuns.FirstOrDefault(r => r.Id == runId);
        if (run is null || run.Kind != AgentRunKind.WorkInit || run.Reported || run.WorkItemId is null)
        {
            return WorkflowResult.Fail("No open Work Init run with that ID.");
        }

        var workItem = db.WorkItems.Single(w => w.Id == run.WorkItemId);
        var known = db.Projects.Select(p => p.Id).ToHashSet();
        if (result.Features.Count == 0)
        {
            return WorkflowResult.Fail("At least one Feature is required.");
        }

        if (result.Projects.Any(p => !known.Contains(p.ProjectId)) || result.Features.Any(f => !known.Contains(f.ProjectId)))
        {
            return WorkflowResult.Fail("Unknown project ID.");
        }

        if (result.Features.Any(f => string.IsNullOrWhiteSpace(f.Name)))
        {
            return WorkflowResult.Fail("Every Feature needs a name.");
        }

        if (workItem.System is not (WorkItemSystem.AdHoc or WorkItemSystem.CustomUrl) && !string.IsNullOrWhiteSpace(result.Dossier))
        {
            workItem.Dossier = result.Dossier.Trim();
        }

        workItem.Description = Prefer(result.Description, workItem.Description);
        workItem.RepoSteps = Prefer(result.ReproSteps, workItem.RepoSteps);
        workItem.AcceptanceCriteria = Prefer(result.AcceptanceCriteria, workItem.AcceptanceCriteria);
        var written = result.Features.Select(f => f.ProjectId).ToHashSet();
        var projects = result.Projects.Where(p => !written.Contains(p.ProjectId)).Select(p => p with { Writes = false })
            .Concat(written.Select(id => new WorkInitProject(id, true)))
            .DistinctBy(p => p.ProjectId)
            .ToList();
        workItem.InitPlan = new WorkInitPlan(projects, result.Features).ToJson();
        workItem.LastError = null;
        MarkReported(run, AgentRunOutcome.Completed);
        return WorkflowResult.Success;
    }

    public WorkflowResult CompleteImport(Guid runId, ImportResult result)
    {
        var run = db.AgentRuns.FirstOrDefault(r => r.Id == runId);
        if (run is null || run.Kind != AgentRunKind.Import || run.Reported || run.WorkItemId is null)
        {
            return WorkflowResult.Fail("No open import run with that ID.");
        }

        var item = db.WorkItems.Single(w => w.Id == run.WorkItemId);
        item.ExternalId = Prefer(result.ExternalId, item.ExternalId);
        item.ExternalUrl = Prefer(result.ExternalUrl, item.ExternalUrl);
        item.Name = Prefer(result.Title, item.Name)!;
        item.Description = Prefer(result.Description, item.Description);
        item.AcceptanceCriteria = Prefer(result.AcceptanceCriteria, item.AcceptanceCriteria);
        item.RepoSteps = Prefer(result.ReproSteps, item.RepoSteps);
        item.Dossier = Prefer(result.Dossier, item.Dossier);
        item.LastError = null;
        MarkReported(run, AgentRunOutcome.Completed);
        return WorkflowResult.Success;
    }

    /// <summary>A Work Init or import run that could not do its job; the Work Item is left unchanged (WI-11).</summary>
    public WorkflowResult Fail(Guid runId, string reason)
    {
        var run = db.AgentRuns.FirstOrDefault(r => r.Id == runId);
        if (run is null || run.Reported || run.WorkItemId is null)
        {
            return WorkflowResult.Fail("No open Work Item run with that ID.");
        }

        var item = db.WorkItems.Single(w => w.Id == run.WorkItemId);
        item.LastError = $"{run.Kind} failed: {reason}";
        if (run.Kind == AgentRunKind.WorkInit && item.Status == WorkItemStatus.Ready)
        {
            item.Status = WorkItemStatus.Unapproved;
        }

        MarkReported(run, AgentRunOutcome.Failed);
        return WorkflowResult.Success;
    }

    private (AgentRun? Run, string? Error) OpenFeatureRun(Guid runId, AgentRunKind? kind)
    {
        var run = db.AgentRuns.FirstOrDefault(r => r.Id == runId);
        if (run is null || run.FeatureId is null)
        {
            return (null, "No Feature run with that ID.");
        }

        if (run.Reported || run.EndedAt is not null)
        {
            return (null, "This run has already reported.");
        }

        if (kind is not null && run.Kind != kind)
        {
            return (null, $"This call is not valid for a {run.Kind} run.");
        }

        return (run, null);
    }

    private static string? Prefer(string? value, string? fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static LogAuthor AuthorOf(AgentRun run) => new(run.AgentId, run.ReviewAgentId, run.ProcessId?.ToString());

    private void MarkReported(AgentRun run, AgentRunOutcome outcome)
    {
        run.Reported = true;
        run.ReportedAt = clock.UtcNow;
        run.Outcome = outcome;
        db.SaveChanges();
    }
}

/// <summary>The PR dossier document: the title as a heading, then the description.</summary>
public static class PrDossier
{
    public static string Format(string title, string description) => $"# {title}\n\n{description}\n";

    public static (string Title, string Description)? Parse(string? contents)
    {
        if (string.IsNullOrWhiteSpace(contents) || !contents.StartsWith("# ", StringComparison.Ordinal))
        {
            return null;
        }

        var newline = contents.IndexOf('\n');
        var title = (newline < 0 ? contents[2..] : contents[2..newline]).Trim();
        var description = newline < 0 ? "" : contents[(newline + 1)..].Trim();
        return (title, description);
    }
}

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

/// <summary>
/// A Work Init plan kept on the Work Item until a Repo Group is available (RG-16). It holds only the planned Features:
/// the Projects live in the Work Item's Project list (AFC-8b). <see cref="Projects"/> is set only on plans stored
/// before schema version 5, which the upgrade moves into the list (AFC-8c).
/// </summary>
public sealed record WorkInitPlan(IReadOnlyList<WorkInitProject>? Projects, IReadOnlyList<WorkInitFeature> Features)
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static WorkInitPlan Of(IReadOnlyList<WorkInitFeature> features) => new(null, features);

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
    string? Dossier,
    string? Announce = null);

public sealed record SummaryCompletion(bool Ok, string? Error, Guid? SummaryId, IReadOnlyList<Guid> Linked, IReadOnlyList<Guid> Skipped)
{
    public static SummaryCompletion Fail(string error) => new(false, error, null, [], []);
}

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

        if (IgnoreLateReport(run) is { } late)
        {
            return late;
        }

        if (run.Status == FeatureStatus.Implementation)
        {
            return WorkflowResult.Fail("Implementation runs report with complete-implementation.");
        }

        if (Validate(run) is { } refusal)
        {
            return refusal;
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

        if (IgnoreLateReport(run) is { } late)
        {
            return late;
        }

        if (string.IsNullOrWhiteSpace(prTitle) || string.IsNullOrWhiteSpace(prDescription))
        {
            return WorkflowResult.Fail("prTitle and prDescription are required.");
        }

        if (!string.IsNullOrWhiteSpace(branch) && !Git.BranchNames.IsSafe(branch.Trim()))
        {
            // The name reaches other agents' prompts; refuse it before anything is stored (PR #16 security review 1).
            return WorkflowResult.Fail($"branch \"{branch.Trim()}\" is not accepted. {Git.BranchNames.Rule}");
        }

        if (Validate(run) is { } refusal)
        {
            return refusal;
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
        _features.AddLog(feature, LogType.Comment, FeatureStatus.Implementation, $"Implementation finished. Pull request title: {prTitle.Trim()}", AuthorOf(run), systemResolved: true);
        MarkReported(run, AgentRunOutcome.Completed);
        return WorkflowResult.Success;
    }

    /// <summary>
    /// A step agent reports what stays unresolved (WI-133 R2.1). Only StepAgent runs may block: a review reports through
    /// its one comment and a resolver escalates with a comment, so Approval or a block is never moved by them (R1.7).
    /// </summary>
    public WorkflowResult Block(Guid runId, string comment)
    {
        if (db.AgentRuns.Any(r => r.Id == runId && r.Kind == AgentRunKind.BuildTest))
        {
            return CompleteValidation(runId, "blocked", comment, null, null);
        }

        var (run, error) = OpenFeatureRun(runId, AgentRunKind.StepAgent);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        if (IgnoreLateReport(run) is { } late)
        {
            return late;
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

        if (run.Kind == AgentRunKind.BuildTest)
        {
            return WorkflowResult.Fail(WrongValidationCall);
        }

        // A review's comment ends its run without a verdict, so it never approves anything (WI-145 R9).
        if (run.Kind == AgentRunKind.Review)
        {
            return CloseReview(run, content, verdict: null);
        }

        // A blocked run's comment is its escalation and is never refused (R4.7).
        var result = _features.Comment(run.FeatureId!.Value, AuthorOf(run), content);
        if (result.Ok && run.Kind == AgentRunKind.Blocked)
        {
            MarkReported(run, AgentRunOutcome.Completed);
        }

        return result;
    }

    /// <summary>
    /// A review agent's report with its verdict (WI-145 R8, R9). A malformed report is refused and the run stays open, so the
    /// agent can correct it. A verdict for another commit than the run reviewed keeps the comment and counts for nothing.
    /// </summary>
    public WorkflowResult Review(Guid runId, string? verdict, string? commit, string? comment)
    {
        var (run, error) = OpenFeatureRun(runId, AgentRunKind.Review);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        ReviewVerdict? parsed = verdict?.Trim().ToLowerInvariant() switch
        {
            "approved" => ReviewVerdict.Approved,
            "blocking" => ReviewVerdict.Blocking,
            _ => null,
        };
        if (parsed is null)
        {
            return WorkflowResult.Fail("verdict must be \"approved\" or \"blocking\".");
        }

        if (string.IsNullOrWhiteSpace(comment))
        {
            return WorkflowResult.Fail("A comment is required.");
        }

        var named = commit?.Trim();
        if (!Git.CommitHash.IsFull(named))
        {
            return WorkflowResult.Fail("commit must be the full hash of the commit you reviewed.");
        }

        var counts = Git.CommitHash.Same(named, run.ReviewedCommit);
        var result = CloseReview(run, comment, counts ? parsed : null);
        if (result.Ok && !counts)
        {
            var feature = db.Features.Single(f => f.Id == run.FeatureId);
            _features.AddLog(feature, LogType.Comment, feature.Status,
                $"The verdict of this review does not count: it names commit {named}, but the run was started for {run.ReviewedCommit ?? "no recorded commit"}.",
                LogAuthor.DevCraft, systemResolved: true);
            db.SaveChanges();
        }

        return result;
    }

    /// <summary>
    /// Ends a review run with its comment and, when it gave one that counts, its verdict. Refused once while required reading
    /// is not acknowledged (D2).
    /// </summary>
    private WorkflowResult CloseReview(AgentRun run, string comment, ReviewVerdict? verdict)
    {
        if (Validate(run, refuseOnce: true) is { } refusal)
        {
            return refusal;
        }

        var result = _features.Comment(run.FeatureId!.Value, AuthorOf(run), comment);
        if (result.Ok)
        {
            run.ReviewVerdict = verdict;
            MarkReported(run, AgentRunOutcome.Completed);
        }

        return result;
    }

    private const string WrongValidationCall = "This call is not valid for a Build & Test run. End it with POST /api/runs/{runId}/validation/complete.";

    /// <summary>
    /// The end of a Build &amp; Test run (WI-145 R33, R34). It only says that the agent is done or could not do it: DevCraft
    /// decides from the commands it ran itself. Neither outcome moves the Feature.
    /// </summary>
    public WorkflowResult CompleteValidation(Guid runId, string? outcome, string? comment, int? testsPassed, int? testsFailed)
    {
        var (run, error) = OpenFeatureRun(runId, AgentRunKind.BuildTest);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        var said = outcome?.Trim().ToLowerInvariant();
        if (said is not ("finished" or "blocked"))
        {
            return WorkflowResult.Fail("outcome must be \"finished\" or \"blocked\".");
        }

        if (string.IsNullOrWhiteSpace(comment))
        {
            return WorkflowResult.Fail("A comment is required.");
        }

        if (db.ValidationCommands.Any(c => c.RunId == runId && c.EndedAt == null))
        {
            return WorkflowResult.Fail("A command of this run is still running. Wait for it, then report.");
        }

        run.Payload = (Workflow.AutoMerge.ValidationPayload.Of(run)! with
        {
            Outcome = said, Comment = comment.Trim(), TestsPassed = testsPassed, TestsFailed = testsFailed,
        }).ToJson();
        MarkReported(run, AgentRunOutcome.Completed);
        return WorkflowResult.Success;
    }

    /// <summary>
    /// The Blocked agent resolved the block (WI-133 R3.2, R3.4). The block it was started for is checked first; a stale
    /// unblock changes nothing. The resolution comment is saved with the status change, so a rejected unblock leaves no
    /// comment that reads as accepted.
    /// </summary>
    public WorkflowResult Unblock(Guid runId, string comment)
    {
        var (run, error) = OpenFeatureRun(runId, AgentRunKind.Blocked);
        if (run is null)
        {
            return WorkflowResult.Fail(error!);
        }

        if (IgnoreStaleResolution(run) is { } stale)
        {
            return stale;
        }

        if (Validate(run) is { } refusal)
        {
            return refusal;
        }

        var result = _features.Unblock(run.FeatureId!.Value, comment, AuthorOf(run));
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
        var known = db.Projects.ToDictionary(p => p.Id, p => p.Name);
        if (result.Projects.Any(p => !known.ContainsKey(p.ProjectId)) || result.Features.Any(f => !known.ContainsKey(f.ProjectId)))
        {
            return WorkflowResult.Fail("Unknown project ID.");
        }

        if (result.Features.Any(f => string.IsNullOrWhiteSpace(f.Name)))
        {
            return WorkflowResult.Fail("Every Feature needs a name.");
        }

        var links = db.WorkItemProjects.Where(p => p.WorkItemId == workItem.Id).ToList();
        var planned = PlannedList(result);
        var invalid = CheckPlan(links, planned, result.Features, known);
        if (invalid is not null)
        {
            return WorkflowResult.Fail(invalid);
        }

        if (workItem.System is not (WorkItemSystem.AdHoc or WorkItemSystem.CustomUrl) && !string.IsNullOrWhiteSpace(result.Dossier))
        {
            workItem.Dossier = result.Dossier.Trim();
        }

        workItem.Description = Prefer(result.Description, workItem.Description);
        workItem.RepoSteps = Prefer(result.ReproSteps, workItem.RepoSteps);
        workItem.AcceptanceCriteria = Prefer(result.AcceptanceCriteria, workItem.AcceptanceCriteria);
        ApplyPlannedList(workItem.Id, links, planned);
        workItem.InitPlan = WorkInitPlan.Of(result.Features).ToJson();
        workItem.ClearError();
        MarkReported(run, AgentRunOutcome.Completed);
        return WorkflowResult.Success;
    }

    /// <summary>
    /// The agent's final list: every Project it reported, with Projects that only appear on a Feature counted as Writes.
    /// </summary>
    private static Dictionary<Guid, bool> PlannedList(WorkInitResult result)
    {
        var planned = new Dictionary<Guid, bool>();
        foreach (var project in result.Projects)
        {
            planned[project.ProjectId] = project.Writes;
        }

        foreach (var feature in result.Features)
        {
            planned.TryAdd(feature.ProjectId, true);
        }

        return planned;
    }

    /// <summary>The plan rules (CL-001, CL-003, CL-004, AFC-8a); returns the first broken rule.</summary>
    private static string? CheckPlan(
        List<WorkItemProject> links,
        Dictionary<Guid, bool> planned,
        IReadOnlyList<WorkInitFeature> features,
        Dictionary<Guid, string> names)
    {
        var dropped = links.Where(l => !planned.ContainsKey(l.ProjectId)).Select(l => names[l.ProjectId]).ToList();
        if (dropped.Count > 0)
        {
            return "Keep every Project in the Work Item's list. Missing: " + string.Join(", ", dropped) + ".";
        }

        var raised = links.Where(l => !l.Writes && planned[l.ProjectId]).Select(l => names[l.ProjectId]).ToList();
        if (raised.Count > 0)
        {
            return string.Join(", ", raised) + " is Reference Only; only the operator can make it Writes.";
        }

        var onReference = features.Where(f => !planned[f.ProjectId]).Select(f => names[f.ProjectId]).Distinct().ToList();
        if (onReference.Count > 0)
        {
            return "No Feature may target a Reference Only Project: " + string.Join(", ", onReference) + ".";
        }

        var written = planned.Where(p => p.Value).Select(p => p.Key).ToList();
        if (written.Count == 0)
        {
            return "At least one Project must stay Writes.";
        }

        var wrong = written.Where(id => features.Count(f => f.ProjectId == id) != 1).Select(id => names[id]).ToList();
        return wrong.Count > 0
            ? "Plan exactly one Feature for each Writes Project. Check: " + string.Join(", ", wrong) + "."
            : null;
    }

    /// <summary>Writes the agent's additions and downgrades to the Project list straight away (AFC-8a).</summary>
    private void ApplyPlannedList(Guid workItemId, List<WorkItemProject> links, Dictionary<Guid, bool> planned)
    {
        foreach (var (projectId, writes) in planned)
        {
            var link = links.FirstOrDefault(l => l.ProjectId == projectId);
            if (link is null)
            {
                db.WorkItemProjects.Add(new WorkItemProject { WorkItemId = workItemId, ProjectId = projectId, Writes = writes, AddedBy = ProjectLinkSource.Agent });
            }
            else if (link.Writes && !writes)
            {
                link.Writes = false;
                link.ChangedByAgent = true;
            }
        }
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
        item.ClearError();
        MarkReported(run, AgentRunOutcome.Completed);
        return WorkflowResult.Success;
    }

    /// <summary>
    /// Records a Summary run's result (R5.4, ANALYSIS-004): one summary, linked to the source ids captured at start that
    /// still exist and are still unsummarized. Sources skipped for that reason are listed. When none remain the run fails.
    /// </summary>
    public SummaryCompletion CompleteSummary(Guid runId, string? contents)
    {
        var run = db.AgentRuns.FirstOrDefault(r => r.Id == runId);
        var payload = run is null ? null : Situation.SummaryRunPayload.FromJson(run.Payload);
        if (run is null || run.Kind != AgentRunKind.Summary || run.Reported || run.EndedAt is not null || payload is null)
        {
            return SummaryCompletion.Fail("No open summary run with that ID.");
        }

        if (string.IsNullOrWhiteSpace(contents))
        {
            return SummaryCompletion.Fail("contents is required.");
        }

        var ids = payload.SourceIds.ToHashSet();
        var linked = new List<Guid>();
        var dates = new List<(DateTime From, DateTime To)>();
        var summary = new LogSummary { SummaryType = payload.Level, Contents = contents.Trim(), DateCreated = clock.UtcNow };
        if (payload.FromEntries)
        {
            foreach (var entry in db.SALogEntries.Where(e => ids.Contains(e.Id) && e.SummaryId == null && !e.LegacySummarized).ToList())
            {
                entry.Summary = summary;
                linked.Add(entry.Id);
                dates.Add((entry.LogDate, entry.LogDate));
            }
        }
        else
        {
            foreach (var source in db.LogSummaries.Where(s => ids.Contains(s.Id) && s.SummaryId == null && !s.LegacySummarized).ToList())
            {
                source.Summary = summary;
                linked.Add(source.Id);
                dates.Add((source.CoveredFrom ?? source.DateCreated, source.CoveredTo ?? source.DateCreated));
            }
        }

        var skipped = payload.SourceIds.Where(id => !linked.Contains(id)).ToList();
        if (linked.Count == 0)
        {
            db.ChangeTracker.Clear();
            var failed = db.AgentRuns.Single(r => r.Id == runId);
            MarkReported(failed, AgentRunOutcome.Failed);
            return new SummaryCompletion(false, "None of the run's sources still exist unsummarized; no summary was created.", null, linked, skipped);
        }

        summary.CoveredFrom = dates.Min(d => d.From);
        summary.CoveredTo = dates.Max(d => d.To);
        db.LogSummaries.Add(summary);
        MarkReported(run, AgentRunOutcome.Completed); // saves the summary, the links and the run together
        return new SummaryCompletion(true, null, summary.Id, linked, skipped);
    }

    /// <summary>
    /// Checks a completing run's reading (WI-132 R4.8-R4.10, TASK-164, TASK-165). A run that requested the manifest with
    /// its run ID is refused while a required resource is not acknowledged; with <paramref name="refuseOnce"/> (review
    /// runs, D2) only the first time, recorded in <see cref="AgentRun.CompletionRefusedAt"/>. A run that is not refused but
    /// has gaps, or never requested the manifest, gets a system-resolved warning entry; the run completes as before.
    /// </summary>
    private WorkflowResult? Validate(AgentRun run, bool refuseOnce = false)
    {
        var validator = new CompletionValidator(db);
        var missing = validator.Missing(run);
        var validated = run.ManifestRequestedAt is not null;
        if (validated && missing.Count == 0)
        {
            return null;
        }

        if (validated && (!refuseOnce || run.CompletionRefusedAt is null))
        {
            if (refuseOnce)
            {
                run.CompletionRefusedAt = clock.UtcNow;
                db.SaveChanges();
            }

            return WorkflowResult.Fail(CompletionValidator.Refusal(missing));
        }

        var feature = db.Features.Single(f => f.Id == run.FeatureId);
        _features.AddLog(feature, LogType.Comment, feature.Status, CompletionValidator.Warning(run, missing, validated), LogAuthor.Operator, systemResolved: true);
        return null;
    }

    /// <summary>A Work Init, import or Summary run that could not do its job; nothing is changed (WI-11, R5.4).</summary>
    public WorkflowResult Fail(Guid runId, string reason, bool authRequired = false)
    {
        var summaryRun = db.AgentRuns.FirstOrDefault(r => r.Id == runId && r.Kind == AgentRunKind.Summary);
        if (summaryRun is not null)
        {
            if (summaryRun.Reported || summaryRun.EndedAt is not null)
            {
                return WorkflowResult.Fail("This run has already reported.");
            }

            MarkReported(summaryRun, AgentRunOutcome.Failed);
            return WorkflowResult.Success;
        }

        var run = db.AgentRuns.FirstOrDefault(r => r.Id == runId);
        if (run is null || run.Reported || run.WorkItemId is null)
        {
            return WorkflowResult.Fail("No open Work Item run with that ID.");
        }

        var item = db.WorkItems.Single(w => w.Id == run.WorkItemId);
        item.SetError(
            authRequired
                ? $"{run.Kind} failed: the tracker needs an interactive sign-in. {reason}"
                : $"{run.Kind} failed: {reason}",
            clock.UtcNow);
        if (authRequired && run.Kind == AgentRunKind.WorkInit)
        {
            run.Payload = WorkInitFailure.AuthRequiredPayload;
        }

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
            return (null, run.Kind == AgentRunKind.BuildTest ? WrongValidationCall : $"This call is not valid for a {run.Kind} run.");
        }

        return (run, null);
    }

    /// <summary>
    /// A run that reports after its Feature left the status it worked on (the operator moved it) must not change the
    /// Feature (D14). The run is closed as Canceled and the Feature gets a comment. Comments stay unguarded.
    /// </summary>
    private WorkflowResult? IgnoreLateReport(AgentRun run)
    {
        var feature = db.Features.Single(f => f.Id == run.FeatureId);
        if (run.Status is null || run.Status == feature.Status)
        {
            return null;
        }

        _features.AddLog(feature, LogType.Comment, feature.Status,
            $"A late report from the {run.Status} run was ignored; the Feature is now {feature.Status}.", LogAuthor.Operator, systemResolved: true);
        MarkReported(run, AgentRunOutcome.Canceled);
        return WorkflowResult.Fail($"This run worked on {run.Status}, but the Feature is now {feature.Status}; the report was ignored.");
    }

    /// <summary>
    /// A resolver's unblock that no longer matches the Feature (WI-133 R3.4): the Feature is no longer blocked, or its
    /// latest Block entry or original stage is not the one the resolver was started for. Closed as a late report.
    /// </summary>
    private WorkflowResult? IgnoreStaleResolution(AgentRun run)
    {
        var feature = db.Features.Single(f => f.Id == run.FeatureId);
        var block = _features.LatestBlock(feature.Id);
        var payload = ResolverPayload.FromJson(run.Payload);
        var current = feature.Status == FeatureStatus.Blocked
                      && block is not null
                      && (payload is null || (payload.BlockEntryId == block.Id && payload.OriginalStage == block.Status));
        if (current)
        {
            return null;
        }

        _features.AddLog(feature, LogType.Comment, feature.Status,
            $"A late report from the Blocked run was ignored; it was started for an earlier block and the Feature is now {feature.Status}.", LogAuthor.Operator, systemResolved: true);
        MarkReported(run, AgentRunOutcome.Canceled);
        return WorkflowResult.Fail($"This run was started for an earlier block; the Feature is now {feature.Status} and the report was ignored.");
    }

    private static string? Prefer(string? value, string? fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static LogAuthor AuthorOf(AgentRun run) => new(run.AgentId, run.ReviewAgentId, run.ProcessId?.ToString()) { RunId = run.Id };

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

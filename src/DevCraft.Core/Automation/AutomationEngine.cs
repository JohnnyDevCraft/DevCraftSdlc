using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Logging;
using DevCraft.Core.Situation;
using DevCraft.Core.Workflow;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

public enum SummaryStartStatus
{
    Started,
    Nothing,
    Conflict,
    Invalid,
    Failed,
}

public sealed record SummaryStartResult(SummaryStartStatus Status, Guid? RunId = null, string? Error = null, int Sources = 0);

public sealed record ImportStartResult(bool Ok, string? Error, Guid? WorkItemId, Guid? RunId)
{
    public static ImportStartResult Fail(string error) => new(false, error, null, null);
}

/// <summary>
/// One pass of the automation loop (AU-1 to AU-27, RG-6 to RG-15). The service calls <see cref="TickAsync"/> every
/// minute and after operator actions.
/// </summary>
public sealed partial class AutomationEngine(
    DevCraftDbContext db,
    AutomationOptions options,
    IClock clock,
    IAgentLauncher launcher,
    ISessionControl sessions,
    IGitInspector git,
    PullRequestService pullRequests,
    AgentPromptBuilder prompts,
    IServiceActivityLog? log = null,
    Git.ILocalGit? localGit = null)
{
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;

    /// <summary>Remote detection and base resolution for local-only repositories (WI-143 R6).</summary>
    private readonly Git.ILocalGit _local = localGit ?? new Git.LocalGit();

    private readonly FeatureWorkflow _features = new(db, clock);

    public async Task<TickReport> TickAsync(bool startup = false, CancellationToken cancellationToken = default)
    {
        var report = new TickReport { At = clock.UtcNow };
        Housekeeping(startup);
        report.WakeAfter = NextStopStep();
        new RepoAvailability(db, git, options.BaseBranch, clock).ResetReleasedCopies(report);
        LogCleanupChanges(report);
        AssignInitPlans(report);
        new WorkingCopyAllocator(db, git, options.BaseBranch).Allocate(report);
        await CreatePendingPullRequestsAsync(report, cancellationToken);
        if (!options.Stopping)
        {
            StartEligibleRuns(report);
        }

        return report;
    }

    /// <summary>
    /// Writes cleanup state changes to the service log once, not on every tick (D8). The operator's Reset and Retry call it
    /// too, so their failures and recoveries read the same as the loop's.
    /// </summary>
    public void LogCleanupChanges(TickReport report)
    {
        foreach (var failure in report.CleanupFailures.Where(f => f.Changed))
        {
            _log.Log(LogLevel.Warning, "Automation", "cleanup", $"Working copy {failure.Path} could not return to its base branch and is held back: {failure.Reason}");
        }

        foreach (var path in report.RecoveredCopies)
        {
            _log.Log(LogLevel.Information, "Automation", "cleanup", $"Working copy {path} is back on its base branch and available again.");
        }
    }

    /// <summary>Starts an import run for a tracker Work Item (WI-7, CL-027). Counts against the agent limit.</summary>
    public WorkflowResult StartImport(Guid workItemId, string reference)
    {
        if (options.Stopping)
        {
            return WorkflowResult.Fail(RunMessages.Stopping);
        }

        var item = db.WorkItems.FirstOrDefault(w => w.Id == workItemId);
        if (item is null)
        {
            return WorkflowResult.Fail("Work Item not found.");
        }

        var skillName = DossierSkillName(item.System);
        if (skillName is null)
        {
            return WorkflowResult.Fail($"{item.System} Work Items have no tracker to import from.");
        }

        var skill = db.Skills.FirstOrDefault(s => s.Name == skillName)?.Content ?? TrackerInstructions.For(item.System);

        if (OpenRunCount() >= options.MaxConcurrentAgents)
        {
            return WorkflowResult.Fail("The agent limit is reached. Try again when a run finishes.");
        }

        if (!TryResolveBuiltIn(out var system, out var choice, out var error))
        {
            return WorkflowResult.Fail(error!);
        }

        var run = new AgentRun { Kind = AgentRunKind.Import, WorkItemId = item.Id, StartedAt = clock.UtcNow };
        var workingDirectory = WorkItemFolder(item);
        var prompt = prompts.BuildImport(item, run, skill, reference, workingDirectory);
        return Launch(run, system!, choice!.Model, choice.ThinkingLevel, workingDirectory, prompt, null, null)
            ? WorkflowResult.Success
            : WorkflowResult.Fail(item.LastError ?? "The import agent could not be started.");
    }

    /// <summary>
    /// Creates a Work Item from a tracker URL and starts an import run with the agent system, model and thinking level
    /// the operator chose (WI-12). The Work Item starts Unapproved with automation None.
    /// </summary>
    public ImportStartResult StartImportFromUrl(WorkItemSystem system, string url, Guid agentSystemId, Guid modelId, Guid? thinkingLevelId)
    {
        if (options.Stopping)
        {
            return ImportStartResult.Fail(RunMessages.Stopping);
        }

        if (system is not (WorkItemSystem.ADO or WorkItemSystem.Jira or WorkItemSystem.Trello))
        {
            return ImportStartResult.Fail("Choose ADO, Jira or Trello.");
        }

        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return ImportStartResult.Fail("Enter the Work Item's http or https URL.");
        }

        var agentSystem = db.AgentSystems.FirstOrDefault(s => s.Id == agentSystemId && s.Active);
        if (agentSystem is null)
        {
            return ImportStartResult.Fail("Choose an active agent system.");
        }

        var model = db.AgentSystemModels.FirstOrDefault(m => m.Id == modelId && m.AgentSystemId == agentSystemId);
        if (model is null)
        {
            return ImportStartResult.Fail("The model does not belong to that agent system.");
        }

        AgentThinkingLevel? level = null;
        if (thinkingLevelId is not null)
        {
            level = db.AgentThinkingLevels.FirstOrDefault(t => t.Id == thinkingLevelId && t.AgentSystemId == agentSystemId);
            if (level is null)
            {
                return ImportStartResult.Fail("The thinking level does not belong to that agent system.");
            }
        }

        if (OpenRunCount() >= options.MaxConcurrentAgents)
        {
            return ImportStartResult.Fail("The agent limit is reached. Try again when a run finishes.");
        }

        var item = new WorkItemWorkflow(db, clock).Create(new WorkItem
        {
            Name = "Importing " + uri,
            System = system,
            ExternalUrl = uri.ToString(),
            AutomationLevel = AutomationLevel.None,
        });
        var skillName = DossierSkillName(system)!;
        var how = db.Skills.FirstOrDefault(s => s.Name == skillName)?.Content ?? TrackerInstructions.For(system);
        var run = new AgentRun { Kind = AgentRunKind.Import, WorkItemId = item.Id, StartedAt = clock.UtcNow };
        var workingDirectory = WorkItemFolder(item);
        var prompt = prompts.BuildImport(item, run, how, uri.ToString(), workingDirectory);
        return Launch(run, agentSystem, model.Value, level?.Value, workingDirectory, prompt, null, null)
            ? new ImportStartResult(true, null, item.Id, run.Id)
            : ImportStartResult.Fail(item.LastError ?? "The import agent could not be started.");
    }

    public static string? DossierSkillName(WorkItemSystem system) => system switch
    {
        WorkItemSystem.ADO => "Ado WorkItem Dossier",
        WorkItemSystem.Jira => "Jira WorkItem Dossier",
        WorkItemSystem.Trello => "Trello WorkItem Dossier",
        _ => null,
    };

    private void NoteFailure(AgentRun run, string message)
    {
        var (exitCode, tail) = RunLogTail(run);
        var summary = exitCode is null ? $"{run.Kind} failed: {message}" : $"{run.Kind} failed (exit {exitCode}): {message}";
        var detail = tail.Length == 0 ? summary : $"{summary}{Environment.NewLine}{tail}";
        var related = new Dictionary<string, string> { ["runId"] = run.Id.ToString() };
        if (run.WorkItemId is Guid wi)
        {
            related["workItemId"] = wi.ToString();
        }

        if (run.FeatureId is Guid fi)
        {
            related["featureId"] = fi.ToString();
        }

        _log.Log(LogLevel.Error, "Automation", run.Kind.ToString(), detail, relatedIds: related);

        if (run.WorkItemId is Guid workItemId)
        {
            var item = db.WorkItems.Single(w => w.Id == workItemId);
            item.SetError(detail, clock.UtcNow);
            if (run.Kind == AgentRunKind.WorkInit && item.Status == WorkItemStatus.Ready)
            {
                item.Status = WorkItemStatus.Unapproved;
            }

            return;
        }

        // A resolver that failed, timed out or could not start leaves the operator an action (WI-133 R4.3).
        NoteOnFeature(run, run.Kind == AgentRunKind.Blocked ? $"{message} {RunMessages.ResolverAction}" : message,
            block: run.Kind == AgentRunKind.StepAgent);
    }

    /// <summary>
    /// The agent's exit code, from the session's exit marker, and the last 20 output lines of the run's log without
    /// DevCraft's own lines (R10.4). For the failure message only; never for the run's outcome (R4.4).
    /// </summary>
    private (int? ExitCode, string Tail) RunLogTail(AgentRun run)
    {
        var markers = SessionMarkers.For(options.RunLogFolder, run.Id);
        int? exitCode = File.Exists(markers.Exit) && int.TryParse(ReadOrEmpty(markers.Exit).Trim(), out var marked) ? marked : null;
        var file = Path.Combine(options.RunLogFolder, $"{run.Id:N}.log");
        if (!File.Exists(file))
        {
            return (exitCode, "");
        }

        var output = new List<string>();
        foreach (var line in ReadOrEmpty(file).Split('\n'))
        {
            var text = line.TrimEnd('\r');
            if (text.StartsWith("$ ", StringComparison.Ordinal) || text.StartsWith("[interactive session", StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            output.Add(text);
        }

        return (exitCode, string.Join(Environment.NewLine, output.TakeLast(20)));
    }

    private static string ReadOrEmpty(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch (IOException)
        {
            return "";
        }
    }

    private void NoteOnFeature(AgentRun run, string message, bool block)
    {
        if (run.FeatureId is not Guid featureId)
        {
            return;
        }

        var feature = db.Features.Single(f => f.Id == featureId);
        db.SaveChanges();
        var author = new LogAuthor(run.AgentId, run.ReviewAgentId, run.ProcessId?.ToString());
        if (block && FeatureLifecycle.IsOpen(feature.Status) && feature.Status != FeatureStatus.Blocked)
        {
            _features.Block(featureId, author, message);
        }
        else
        {
            _features.Comment(featureId, author, message);
        }
    }

    private void Close(AgentRun run, AgentRunOutcome outcome)
    {
        run.EndedAt = clock.UtcNow;
        run.Outcome = outcome;
        options.InputWaitsSeen.TryRemove(run.Id, out _);
        if (RunSessions.IdentityOf(run) is { } identity)
        {
            try
            {
                sessions.ClearWaitMarkers(identity);
            }
            catch (Exception exception)
            {
                _log.Log(LogLevel.Warning, "Automation", "session", $"The wait markers of run {run.Id} could not be removed: {exception.Message}", relatedIds: RunIds(run));
            }
        }

        if (run.FeatureId is Guid featureId && run.Kind is AgentRunKind.StepAgent or AgentRunKind.Blocked)
        {
            var feature = db.Features.Single(f => f.Id == featureId);
            feature.IsActive = false;
        }
    }

    /// <summary>
    /// Whether the copy has a remote (WI-143 R6.1). Null when the Feature was blocked: Git could not read the remotes, or
    /// a local-only repository has no single base branch. Otherwise the local target, null for a remote-backed copy.
    /// </summary>
    private (LocalTarget? Local, string? Path)? LocalTargetOf(Feature feature, string workingDirectory)
    {
        var remotes = _local.Remotes(workingDirectory);
        if (!remotes.Ok)
        {
            _features.Block(feature.Id, LogAuthor.Operator, LocalOnlyText.RemotesUnreadable + remotes.Error);
            return null;
        }

        if (!remotes.LocalOnly)
        {
            return (null, workingDirectory);
        }

        var resolved = _local.ResolveLocalBase(workingDirectory, options.BaseBranch);
        if (resolved.Branch is null)
        {
            _features.Block(feature.Id, LogAuthor.Operator, resolved.Error!);
            return null;
        }

        return (new LocalTarget(resolved.Branch), workingDirectory);
    }

    /// <summary>
    /// A local-only Feature skips the pull request (WI-143 R7.2, D8): its branch must exist, differ from the base and hold
    /// at least one commit beyond it; then it moves to Approval with no URL. Nothing is pushed and `gh` never runs.
    /// </summary>
    private void CompleteLocalOnly(Feature feature, AgentRun run, string path, string baseBranch)
    {
        var branch = !string.IsNullOrWhiteSpace(feature.Branch) ? feature.Branch!.Trim() : git.CurrentBranch(path);
        string? problem = branch switch
        {
            null or "" => LocalOnlyText.NoBranch(path),
            _ when !BranchNames.IsSafe(branch) => LocalOnlyText.UnsafeBranch(branch),
            _ when branch == baseBranch => LocalOnlyText.BranchIsBase(branch),
            _ when _local.Tip(path, branch) is null => LocalOnlyText.MissingBranch(branch, path),
            _ when _local.CommitsAhead(path, baseBranch, branch) == 0 => LocalOnlyText.NoCommits(branch, baseBranch),
            _ => null,
        };
        if (problem is not null)
        {
            _features.Block(feature.Id, LogAuthor.Operator, problem);
            return;
        }

        feature.Branch = branch;
        run.PullRequestDone = true;
        db.SaveChanges();
        var related = new Dictionary<string, string> { ["featureId"] = feature.Id.ToString() };
        var moved = _features.MoveToApprovalLocal(feature.Id, branch!, baseBranch, LogAuthor.Operator);
        // A Feature moved by hand meanwhile is not moved again; say so instead of claiming the move (PR #16 review nit).
        _log.Log(moved.Ok ? LogLevel.Information : LogLevel.Warning, "Automation", "local-only", moved.Ok
            ? $"{LocalOnlyText.PrNotRequired}: {feature.Name} ({branch} against {baseBranch})."
            : $"{feature.Name} did not move to Approval: {moved.Error}", relatedIds: related);
    }

    private async Task CreatePendingPullRequestsAsync(TickReport report, CancellationToken cancellationToken)
    {
        var features = db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Include(f => f.WorkItem)
            .Where(f => f.Status == FeatureStatus.Implementation)
            .ToList();
        foreach (var feature in features)
        {
            var run = LatestImplementationRun(feature.Id);
            if (run is null || run.Outcome != AgentRunOutcome.Completed || run.PullRequestDone)
            {
                continue;
            }

            if (feature.Repo is not null)
            {
                var path = WorkingCopyAllocator.PathOf(feature.Repo);
                if (LocalTargetOf(feature, path) is not { } target)
                {
                    continue;
                }

                if (target.Local is { } local)
                {
                    CompleteLocalOnly(feature, run, path, local.BaseBranch);
                    continue;
                }
            }

            var dossier = PrDossier.Parse(db.FeatureDocs.FirstOrDefault(d => d.FeatureId == feature.Id && d.Type == FileType.PRDossier)?.Contents);
            if (dossier is null)
            {
                _features.Block(feature.Id, LogAuthor.Operator, PullRequestBlocks.MissingDossier);
                continue;
            }

            var workingDirectory = feature.Repo is null ? options.DataFolder : WorkingCopyAllocator.PathOf(feature.Repo);
            Directory.CreateDirectory(options.PromptFolder);
            var bodyFile = Path.Combine(options.PromptFolder, $"pr-{feature.Id:N}.md");
            await File.WriteAllTextAsync(bodyFile, dossier.Value.Description, cancellationToken);

            var result = string.IsNullOrWhiteSpace(feature.PullRequestUrl)
                ? await pullRequests.CreateAsync(workingDirectory, options.BaseBranch, feature.Branch, dossier.Value.Title, bodyFile, cancellationToken)
                : await pullRequests.EditAsync(workingDirectory, feature.PullRequestUrl!, dossier.Value.Title, bodyFile, cancellationToken);

            if (!result.Ok)
            {
                report.Errors.Add(result.Error!);
                _features.Block(feature.Id, LogAuthor.Operator, PullRequestBlocks.CreationFailed + result.Error);
                continue;
            }

            run.PullRequestDone = true;
            db.SaveChanges();
            _features.MoveToApproval(feature.Id, result.Url!, LogAuthor.Operator);
        }
    }

    /// <summary>
    /// Creates the Features of a Work Init plan in the first available Repo Group, copying the dossier to each, and moves
    /// the Work Item to InProgress. Without an available group the plan waits for a later pass (CL-036 steps 4 to 6).
    /// </summary>
    private void AssignInitPlans(TickReport report)
    {
        var availability = new RepoAvailability(db, git, options.BaseBranch);
        foreach (var item in db.WorkItems.Where(w => w.InitPlan != null).ToList())
        {
            if (item.Status is WorkItemStatus.Canceled or WorkItemStatus.Complete)
            {
                item.InitPlan = null;
                continue;
            }

            var plan = WorkInitPlan.FromJson(item.InitPlan);
            if (plan is null)
            {
                item.InitPlan = null;
                continue;
            }

            // The Project list decides which repositories the Work Item needs (AFC-8b).
            var links = db.WorkItemProjects.Where(p => p.WorkItemId == item.Id).ToList();
            var written = links.Where(l => l.Writes).Select(l => l.ProjectId).ToList();
            var read = links.Where(l => !l.Writes).Select(l => l.ProjectId).ToList();
            var choice = availability.FindGroup(written, read, report, item.Id);
            if (choice is null)
            {
                report.WaitingForRepoGroup.Add(item.Id);
                continue;
            }

            if (availability.IsLockedNow(choice.Group.Id))
            {
                RepoAvailability.WaitForLockedGroup(report, item.Id, choice);
                report.WaitingForRepoGroup.Add(item.Id);
                continue;
            }

            foreach (var planned in plan.Features)
            {
                var feature = new Feature
                {
                    Name = planned.Name.Trim(),
                    Description = planned.Description ?? "",
                    ProjectId = planned.ProjectId,
                    WorkItemId = item.Id,
                    RepoId = choice.Repos[planned.ProjectId].Id,
                    Status = FeatureStatus.Discovery,
                    StartDate = clock.UtcNow,
                    StatusChangedAt = clock.UtcNow,
                };
                if (!string.IsNullOrWhiteSpace(item.Dossier))
                {
                    feature.Docs.Add(new FeatureDoc { Type = FileType.WorkItemDossier, Contents = item.Dossier });
                }

                if (!string.IsNullOrWhiteSpace(planned.Spec))
                {
                    feature.Docs.Add(new FeatureDoc { Type = FileType.Spec, Contents = planned.Spec });
                }

                db.Features.Add(feature);
            }

            item.InitPlan = null;
            item.Status = WorkItemStatus.InProgress;
            db.SaveChanges();
        }

        db.SaveChanges();
    }

    private AgentRun? LatestImplementationRun(Guid featureId) =>
        db.AgentRuns.Where(r => r.FeatureId == featureId && r.Kind == AgentRunKind.StepAgent && r.Status == FeatureStatus.Implementation)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefault();

    private int OpenRunCount() => db.AgentRuns.Count(r => r.EndedAt == null);

    private void StartEligibleRuns(TickReport report)
    {
        var candidates = new List<(DateTime Order, Guid? FeatureId, Func<bool> Start)>();
        AddWorkInitCandidates(candidates, report);
        AddFeatureCandidates(candidates, report);
        AddReviewCandidates(candidates);

        var available = options.MaxConcurrentAgents - OpenRunCount();
        foreach (var candidate in candidates.OrderBy(c => c.Order))
        {
            if (available <= 0)
            {
                if (candidate.FeatureId is Guid waiting)
                {
                    report.WaitingForSlot.Add(waiting);
                }

                continue;
            }

            if (candidate.Start())
            {
                available--;
                if (candidate.FeatureId is Guid started)
                {
                    report.Started.Add(started);
                }
            }
        }
    }

    private void AddWorkInitCandidates(List<(DateTime, Guid?, Func<bool>)> candidates, TickReport report)
    {
        var ready = db.WorkItems.Where(w => w.Status == WorkItemStatus.Ready).ToList();
        if (ready.Count == 0)
        {
            return;
        }

        if (!TryResolveBuiltIn(out var system, out var choice, out var error))
        {
            report.Errors.Add(error!);
            report.RescanAgents = true;
            _log.Log(LogLevel.Error, "Automation", "resolve-agent", $"WorkInit cannot start for {ready.Count} Ready Work Item(s): {error}");
            return;
        }

        foreach (var item in ready)
        {
            if (item.InitPlan != null
                || db.AgentRuns.Any(r => r.WorkItemId == item.Id && r.Kind == AgentRunKind.WorkInit && r.EndedAt == null))
            {
                continue;
            }

            candidates.Add((item.DateCreated, null, () => LaunchWorkInit(item, system!, choice!, interactive: false)));
        }
    }

    /// <summary>
    /// Reruns WorkItem Init in the operator's default terminal, with the same prompt as the unattended run, so the
    /// operator can complete a tracker sign-in the unattended run could not. The run is tracked like any other: the
    /// agent still reports through the API. An Unapproved Work Item is marked Ready with the run.
    /// </summary>
    public WorkflowResult StartWorkInitInteractive(Guid workItemId)
    {
        if (options.Stopping)
        {
            return WorkflowResult.Fail(RunMessages.Stopping);
        }

        var item = db.WorkItems.FirstOrDefault(w => w.Id == workItemId);
        if (item is null)
        {
            return WorkflowResult.Fail("Work Item not found.");
        }

        if (item.Status is not (WorkItemStatus.Unapproved or WorkItemStatus.Ready))
        {
            return WorkflowResult.Fail("WorkItem Init runs only for Unapproved or Ready Work Items.");
        }

        if (item.InitPlan != null)
        {
            return WorkflowResult.Fail("WorkItem Init already finished; its plan is waiting for a Repo Group.");
        }

        // A run that already reported is finished, even before the loop closes it.
        if (db.AgentRuns.Any(r => r.WorkItemId == item.Id && r.Kind == AgentRunKind.WorkInit && r.EndedAt == null && !r.Reported))
        {
            return WorkflowResult.Fail("WorkItem Init is already running for this Work Item.");
        }

        if (!db.WorkItemProjects.Any(p => p.WorkItemId == item.Id))
        {
            return WorkflowResult.Fail(Workflow.WorkItemWorkflow.NoProjects);
        }

        if (OpenRunCount() >= options.MaxConcurrentAgents)
        {
            return WorkflowResult.Fail("The agent limit is reached. Try again when a run finishes.");
        }

        if (!TryResolveBuiltIn(out var system, out var choice, out var error))
        {
            return WorkflowResult.Fail(error!);
        }

        // Saved with the run, so the loop never sees a Ready item without its open Init run.
        item.Status = WorkItemStatus.Ready;
        item.ClearError();
        return LaunchWorkInit(item, system!, choice!, interactive: true)
            ? WorkflowResult.Success
            : WorkflowResult.Fail(item.LastError ?? "The WorkItem Init agent could not be started.");
    }

    private bool LaunchWorkInit(WorkItem item, AgentSystem system, BuiltInAgentChoice choice, bool interactive)
    {
        var run = new AgentRun { Kind = AgentRunKind.WorkInit, WorkItemId = item.Id, StartedAt = clock.UtcNow, Attended = interactive };
        var workingDirectory = WorkItemFolder(item);
        var skillName = DossierSkillName(item.System);
        var skill = skillName is null ? null : db.Skills.FirstOrDefault(s => s.Name == skillName)?.Content;
        var projects = db.Projects.OrderBy(p => p.Name).ToList();
        var copies = db.Repos.Where(r => r.RepoGroupId != null).GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.Count());
        var links = db.WorkItemProjects.Include(p => p.Project).Where(p => p.WorkItemId == item.Id).ToList();
        var prompt = prompts.BuildWorkInit(item, run, projects, workingDirectory, skill, copies, links);
        return Launch(run, system, choice.Model, choice.ThinkingLevel, workingDirectory, prompt, null, null);
    }

    private void AddFeatureCandidates(List<(DateTime, Guid?, Func<bool>)> candidates, TickReport report)
    {
        var features = db.Features.Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Where(f => !f.IsActive && f.RepoId != null
                        && f.Status != FeatureStatus.Approval && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .ToList();

        foreach (var feature in features)
        {
            // The per-Feature rules live in the shared evaluator (WI-140 R4.2), so Announce and the manifest agree with the loop.
            var next = NextActionEvaluator.ForFeature(db, feature, options.MaxBlockResolutionAttempts);
            if (next.Kind == NextActionKind.NoAgent)
            {
                // Blocked Features too, so the Board can say there is no Blocked agent (WI-133 TASK-032).
                report.NoAgent.Add(feature.Id);
                continue;
            }

            if (next.NeedsEscalation)
            {
                Escalate(feature);
            }

            if (!next.StartsRun)
            {
                continue;
            }

            var agent = db.Agents.Include(a => a.System).Include(a => a.Model).Include(a => a.ThinkingLevel).Single(a => a.Id == next.AgentId);
            var runKind = feature.Status == FeatureStatus.Blocked ? AgentRunKind.Blocked : AgentRunKind.StepAgent;
            candidates.Add((feature.StatusChangedAt, feature.Id, () => StartFeatureRun(feature, agent, runKind)));
        }
    }

    /// <summary>
    /// At the resolution limit nothing starts and one escalation entry is written per block (WI-133 R5.4). The evaluator
    /// decides that it is needed; the write stays here (WI-140 R4.3).
    /// </summary>
    private void Escalate(Feature feature)
    {
        var block = _features.LatestBlock(feature.Id)!;
        ResolutionBudget.MarkEscalated(feature, block, clock.UtcNow);
        _features.AddLog(feature, LogType.Comment, FeatureStatus.Blocked, ResolutionBudget.Escalation(options.MaxBlockResolutionAttempts), LogAuthor.Operator, systemResolved: true);
        db.SaveChanges();
    }

    private bool StartFeatureRun(Feature feature, Agent agent, AgentRunKind kind)
    {
        // Read before the reset below: an operator's Run on a gated step makes the run attended (WI-4 R3.1, Spec R1.6).
        var requested = feature.RunRequested;
        var run = new AgentRun
        {
            Kind = kind,
            FeatureId = feature.Id,
            AgentId = agent.Id,
            Status = feature.Status,
            StartedAt = clock.UtcNow,
            Attended = LaunchModes.Attended(feature.WorkItem.AutomationLevel, agent.Gated, requested),
        };
        var workingDirectory = WorkingCopyAllocator.PathOf(feature.Repo!);
        string prompt;
        var started = $"{kind} run started.";
        if (kind == AgentRunKind.Blocked)
        {
            // Counted in the save that creates the run, and visible in the history (WI-133 R5.2, TASK-021).
            var attempt = ResolutionBudget.Count(feature);
            var limit = options.MaxBlockResolutionAttempts;
            started = attempt <= limit
                ? $"Blocked run started (attempt {attempt} of {limit})."
                : $"Blocked run started after the operator's Run (attempt {attempt}; the automatic limit is {limit}).";

            // The block this resolver is for (WI-133 TASK-010): its unblock is checked against it.
            if (_features.LatestBlock(feature.Id) is { } block)
            {
                run.Payload = new ResolverPayload(block.Id, block.LogDate, block.Status).ToJson();
            }

            prompt = prompts.BuildBlocked(feature, agent, run, workingDirectory);
        }
        else
        {
            LocalTarget? local = null;
            if (feature.Status == FeatureStatus.Implementation)
            {
                // Read on every launch, never cached on the Feature (R6.2); a Git error blocks before anything starts (R6.3).
                if (LocalTargetOf(feature, workingDirectory) is not { } target)
                {
                    return false;
                }

                local = target.Local;
            }

            var skill = feature.Status == FeatureStatus.Implementation && local is null
                ? db.Skills.FirstOrDefault(s => s.Name == AgentPromptBuilder.PrCreationSkillName)?.Content
                : null;
            prompt = prompts.BuildStep(feature, agent, run, workingDirectory, skill, ResumeOf(feature), local);
        }

        feature.RunRequested = false;
        return Launch(run, agent.System, agent.Model.Value, agent.ThinkingLevel?.Value, workingDirectory, prompt, feature, new LogAuthor(agent.Id), started);
    }

    /// <summary>
    /// The block a step run resumes from (WI-133 TASK-029): the latest Block entry was written from this stage and no step
    /// run of this stage has started since, so the Feature was unblocked back to it. A step run a restart released does not
    /// count: it may have ended before it read the block (PR #11 review nit 1, as <see cref="BlockedState.ResolverTried"/>).
    /// </summary>
    private StepResume? ResumeOf(Feature feature)
    {
        var block = _features.LatestBlock(feature.Id);
        if (block?.LogDate is not { } blockedAt || block.Status != feature.Status)
        {
            return null;
        }

        var resumedBefore = db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.StepAgent
                                                  && r.Status == feature.Status && r.StartedAt > blockedAt
                                                  && (r.Outcome == null || r.Outcome != AgentRunOutcome.Released));
        return resumedBefore ? null : new StepResume(block.Id, blockedAt);
    }

    private void AddReviewCandidates(List<(DateTime, Guid?, Func<bool>)> candidates)
    {
        var features = db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Where(f => f.Status == FeatureStatus.Approval && (f.PullRequestUrl != null || (f.RepoId != null && f.Branch != null)))
            .ToList();
        foreach (var feature in features)
        {
            // A Feature with no PR has a review target only when its copy is local-only (R8.1); the tip is read every tick.
            var local = feature.PullRequestUrl is null ? LocalReviewOf(feature) : null;
            if (feature.PullRequestUrl is null && local is null)
            {
                continue;
            }

            if (db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review && r.EndedAt == null))
            {
                continue;
            }

            // PR reviews count from the move to Approval; local reviews also only at the current tip (R8.5, D14).
            var runs = db.AgentRuns
                .Where(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review && r.StartedAt >= feature.StatusChangedAt)
                .Select(r => new { r.ReviewAgentId, r.ReviewedCommit, r.Outcome, r.StartedAt })
                .AsEnumerable()
                .Where(r => local is null || r.ReviewedCommit == local.Tip)
                .ToList();
            var completed = runs.Where(r => r.Outcome == AgentRunOutcome.Completed).Select(r => r.ReviewAgentId).ToHashSet();

            // Any run at the tip, whatever its outcome, stops a reviewer relaunching on every tick. After the operator's
            // Run (PR #16 review B1) only completed runs, and runs started since the request, count for a local review.
            var retryFrom = local is not null && feature.RunRequested ? IncompleteReviews.RetryRequestedAt(db, feature) : null;
            var attempted = runs.Where(r => retryFrom is null || r.Outcome == AgentRunOutcome.Completed || r.StartedAt >= retryFrom)
                .Select(r => r.ReviewAgentId)
                .ToHashSet();
            var agents = AgentSelector.ReviewAgentsFor(db, feature.ProjectId);
            var next = agents.FirstOrDefault(a => !attempted.Contains(a.Id));
            if (local is not null)
            {
                // Only reviews that completed bind the commit Merge Locally merges (PR #16 review B1, R8.5).
                BindReviewedCommit(feature, agents.All(a => completed.Contains(a.Id)) ? local.Tip : null);
                if (next is null && feature.RunRequested)
                {
                    feature.RunRequested = false;
                    db.SaveChanges();
                }
            }

            if (next is null)
            {
                continue;
            }

            candidates.Add((feature.StatusChangedAt, feature.Id, () =>
            {
                var run = new AgentRun
                {
                    Kind = AgentRunKind.Review,
                    FeatureId = feature.Id,
                    ReviewAgentId = next.Id,
                    Status = FeatureStatus.Approval,
                    StartedAt = clock.UtcNow,
                    ReviewedCommit = local?.Tip,
                };
                // A local review reads the Feature's own copy: the branch exists nowhere else (D6, R8.3).
                var workingDirectory = local is null ? ReviewDirectory(feature) : WorkingCopyAllocator.PathOf(feature.Repo!);
                var prompt = prompts.BuildReview(feature, next, run, workingDirectory, local);
                return Launch(run, next.System, next.Model.Value, next.ThinkingLevel?.Value, workingDirectory, prompt, feature, new LogAuthor(null, next.Id));
            }));
        }
    }

    /// <summary>
    /// The local review target of a Feature with no pull request (R8.1): its copy has no remote, its branch exists and the
    /// base resolves. Null otherwise, including when Git cannot be read; nothing is blocked from here.
    /// </summary>
    private LocalReview? LocalReviewOf(Feature feature)
    {
        if (feature.Repo is null || !BranchNames.IsSafe(feature.Branch))
        {
            return null;
        }

        var path = WorkingCopyAllocator.PathOf(feature.Repo);
        if (!git.Exists(path) || _local.Remotes(path) is not { Ok: true, LocalOnly: true })
        {
            return null;
        }

        var resolved = _local.ResolveLocalBase(path, options.BaseBranch);
        if (resolved.Branch is null || _local.Tip(path, feature.Branch) is not { } tip)
        {
            return null;
        }

        return new LocalReview(resolved.Branch, feature.Branch, _local.MergeBase(path, resolved.Branch, feature.Branch), tip);
    }

    /// <summary>
    /// The commit every current review agrees on, or null while one is missing or the tip moved (R8.5, TASK-049).
    /// Saved only when it changes.
    /// </summary>
    private void BindReviewedCommit(Feature feature, string? commit)
    {
        if (feature.ReviewedCommit != commit)
        {
            feature.ReviewedCommit = commit;
            db.SaveChanges();
        }
    }

    /// <summary>A free copy in an unlocked review group, else the Feature's own copy (RG-8, RG-15, WI-143 R4.10).</summary>
    private string ReviewDirectory(Feature feature)
    {
        var busy = db.AgentRuns.Where(r => r.EndedAt == null && r.Kind == AgentRunKind.Review && r.WorkingDirectory != null)
            .Select(r => r.WorkingDirectory!)
            .ToHashSet();
        var reviewCopies = db.Repos.Include(r => r.RepoGroup)
            .Where(r => r.ProjectId == feature.ProjectId && r.RepoGroup != null && r.RepoGroup.ForPrs && !r.RepoGroup.IsLocked
                        && r.CleanupStatus == RepoCleanupStatus.None)
            .OrderBy(r => r.RepoGroup!.SortOrder)
            .ToList();
        foreach (var repo in reviewCopies)
        {
            var path = WorkingCopyAllocator.PathOf(repo);
            if (!busy.Contains(path))
            {
                return path;
            }
        }

        return feature.Repo is null ? options.DataFolder : WorkingCopyAllocator.PathOf(feature.Repo);
    }

    /// <summary>
    /// Starts a tracked run in its own interactive terminal (Spec R1.1): the only way an agent starts. The session identity
    /// is saved on the run before the script is released to start the agent (R5.7), so a session DevCraft cannot find
    /// again never runs. Any failure aborts the script and fails the run with the launcher's message; there is no
    /// headless retry (R1.3, R7).
    /// </summary>
    private bool Launch(
        AgentRun run,
        AgentSystem system,
        string model,
        string? thinkingLevel,
        string workingDirectory,
        string prompt,
        Feature? feature,
        LogAuthor? author,
        string? startMessage = null)
    {
        if (options.Stopping)
        {
            return false; // StopForShutdown has run: nothing new opens (R6.1)
        }

        Directory.CreateDirectory(options.PromptFolder);
        Directory.CreateDirectory(options.RunLogFolder);
        var promptFile = Path.Combine(options.PromptFolder, $"{run.Id:N}.md");
        File.WriteAllText(promptFile, prompt);
        run.WorkingDirectory = workingDirectory;
        run.Interactive = true;
        run.Iteration = feature?.Iteration; // WI-132 R3.2
        db.AgentRuns.Add(run);

        SessionIdentity identity;
        try
        {
            identity = launcher.Start(new AgentLaunch(
                run.Id,
                system,
                model,
                thinkingLevel,
                workingDirectory,
                promptFile,
                Path.Combine(options.RunLogFolder, $"{run.Id:N}.log"),
                WindowTitle(run, feature),
                OperatorPresent: run.Attended && !AgentPromptBuilder.IsFeatureRun(run.Kind),
                FeatureRun: AgentPromptBuilder.IsFeatureRun(run.Kind)));
        }
        catch (Exception exception)
        {
            FailLaunch(run, exception);
            return false;
        }

        try
        {
            RunSessions.Store(run, identity);
            if (feature is not null && author is not null)
            {
                if (run.Kind is AgentRunKind.StepAgent or AgentRunKind.Blocked)
                {
                    feature.IsActive = true;
                }

                _features.AddLog(feature, LogType.Start, feature.Status, startMessage ?? $"{run.Kind} run started.", author with { ProcessId = run.ProcessId.ToString() });
            }

            db.SaveChanges();
            sessions.Release(identity);
        }
        catch (Exception exception)
        {
            TryAbort(identity);
            if (feature is not null && run.Kind is AgentRunKind.StepAgent or AgentRunKind.Blocked)
            {
                feature.IsActive = false;
            }

            FailLaunch(run, exception);
            return false;
        }

        _log.Log(LogLevel.Information, "Automation", "session",
            $"{run.Kind} run {run.Id} opened in terminal '{identity.TerminalId}' (script PID {identity.LeaderPid}, session {identity.SessionId?.ToString() ?? "n/a"}).",
            relatedIds: RunIds(run));
        if (identity.FellBackFrom is not null)
        {
            NoteOnFeature(run, RunMessages.TerminalFellBack(identity.FellBackFrom, identity.TerminalId), block: false);
        }

        return true;
    }

    private void FailLaunch(AgentRun run, Exception exception)
    {
        run.EndedAt = clock.UtcNow;
        run.Outcome = AgentRunOutcome.Failed;
        run.EndReason = AgentRunEndReason.LaunchFailed;
        db.SaveChanges();
        NoteFailure(run, $"The agent could not be started: {exception.Message}");
        db.SaveChanges();
    }

    private void TryAbort(SessionIdentity identity)
    {
        try
        {
            sessions.Abort(identity);
        }
        catch (Exception exception)
        {
            _log.Log(LogLevel.Warning, "Automation", "session", $"Could not abort the session of run {identity.RunId}: {exception.Message}");
        }
    }

    /// <summary>The window title, for the operator only: <c>DevCraft · &lt;Feature or Work Item&gt; · &lt;stage&gt;</c> (R8.1).</summary>
    private string WindowTitle(AgentRun run, Feature? feature)
    {
        var subject = feature?.Name
                      ?? (run.WorkItemId is Guid id ? db.WorkItems.Where(w => w.Id == id).Select(w => w.Name).FirstOrDefault() : null)
                      ?? run.Kind.ToString();
        var stage = run.Kind switch
        {
            AgentRunKind.StepAgent => run.Status?.ToString() ?? "Step",
            _ => run.Kind.ToString(),
        };
        return $"DevCraft · {subject} · {stage}";
    }

    private static Dictionary<string, string> RunIds(AgentRun run)
    {
        var related = new Dictionary<string, string> { ["runId"] = run.Id.ToString() };
        if (run.WorkItemId is Guid wi)
        {
            related["workItemId"] = wi.ToString();
        }

        if (run.FeatureId is Guid fi)
        {
            related["featureId"] = fi.ToString();
        }

        return related;
    }

    /// <summary>
    /// Starts one Summary run for a level of the scale (R5.2–R5.4). It captures the unsummarized sources (log entries,
    /// or summaries of the level below), gives the agent API links to them only (ANALYSIS-003), and runs the Summary
    /// Agent, falling back to the built-in agents.
    /// </summary>
    public SummaryStartResult StartSummary(SummaryType level, string? scale, BuiltInAgentChoice? summaryAgent)
    {
        if (options.Stopping)
        {
            return new SummaryStartResult(SummaryStartStatus.Failed, Error: RunMessages.Stopping);
        }

        scale = Configuration.SituationSettings.NormalizeScale(scale);
        if (!SummaryLevels.IsValid(level, scale))
        {
            return new SummaryStartResult(SummaryStartStatus.Invalid, Error: $"{level} is not a level of the {scale} scale.");
        }

        var open = db.AgentRuns.Where(r => r.Kind == AgentRunKind.Summary && r.EndedAt == null).AsEnumerable()
            .Any(r => SummaryRunPayload.FromJson(r.Payload)?.Level == level);
        if (open)
        {
            return new SummaryStartResult(SummaryStartStatus.Conflict, Error: $"A {level} summary is already running.");
        }

        var source = SummaryLevels.SourceOf(level, scale);
        var links = new List<(Guid Id, DateTime Date, string Path)>();
        if (source is null)
        {
            links.AddRange(db.SALogEntries.Where(e => e.SummaryId == null && !e.LegacySummarized).OrderBy(e => e.LogDate).AsEnumerable()
                .Select(e => (e.Id, e.LogDate, $"/api/sa-log/{e.Id}")));
        }
        else
        {
            links.AddRange(db.LogSummaries.Where(s => s.SummaryType == source && s.SummaryId == null && !s.LegacySummarized).OrderBy(s => s.DateCreated).AsEnumerable()
                .Select(s => (s.Id, s.CoveredFrom ?? s.DateCreated, $"/api/summaries/{s.Id}")));
        }

        if (links.Count == 0)
        {
            return new SummaryStartResult(SummaryStartStatus.Nothing);
        }

        if (OpenRunCount() >= options.MaxConcurrentAgents)
        {
            return new SummaryStartResult(SummaryStartStatus.Failed, Error: "The agent limit is reached. Try again when a run finishes.");
        }

        if (!TryResolveBuiltIn(out var system, out var choice, out var error, summaryAgent))
        {
            _log.Log(LogLevel.Error, "Situation", "summarize", $"The {level} summary cannot start: {error}");
            return new SummaryStartResult(SummaryStartStatus.Failed, Error: error);
        }

        var run = new AgentRun
        {
            Kind = AgentRunKind.Summary,
            StartedAt = clock.UtcNow,
            Payload = new SummaryRunPayload(level, scale, source is null, links.Select(l => l.Id).ToList()).ToJson(),
        };
        var prompt = prompts.BuildSummary(run, level, source, links);
        if (!Launch(run, system!, choice!.Model, choice.ThinkingLevel, options.DataFolder, prompt, null, null))
        {
            return new SummaryStartResult(SummaryStartStatus.Failed, run.Id, "The summary agent could not be started. See the service log.");
        }

        _log.Log(LogLevel.Information, "Situation", "summarize", $"Started a {level} summary of {links.Count} {(source is null ? "log entries" : source + " summaries")}.",
            relatedIds: new Dictionary<string, string> { ["runId"] = run.Id.ToString() });
        return new SummaryStartResult(SummaryStartStatus.Started, run.Id, Sources: links.Count);
    }

    private bool TryResolveBuiltIn(out AgentSystem? system, out BuiltInAgentChoice? choice, out string? error, BuiltInAgentChoice? preferred = null)
    {
        choice = preferred ?? options.BuiltInAgents;
        system = null;
        error = null;
        if (choice is null)
        {
            error = "The built-in agents setting in AppConfig.json is empty. Run the agent scan or set BuiltInAgents.";
            return false;
        }

        var name = choice.System;
        system = db.AgentSystems.Where(s => s.Active).AsEnumerable()
            .FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(s.Executable, name, StringComparison.OrdinalIgnoreCase));
        if (system is null)
        {
            error = $"The built-in agent system '{name}' is not an active agent system.";
            return false;
        }

        return true;
    }

    private string WorkItemFolder(WorkItem item)
    {
        var path = Path.Combine(options.WorkFolder, item.DisplayNumber);
        Directory.CreateDirectory(path);
        return path;
    }
}

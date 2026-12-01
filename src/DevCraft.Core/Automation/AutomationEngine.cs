using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Automation;

/// <summary>
/// One pass of the automation loop (AU-1 to AU-27, RG-6 to RG-15). The service calls <see cref="TickAsync"/> every
/// minute and after operator actions.
/// </summary>
public sealed class AutomationEngine(
    DevCraftDbContext db,
    AutomationOptions options,
    IClock clock,
    IAgentLauncher launcher,
    IGitInspector git,
    PullRequestService pullRequests,
    AgentPromptBuilder prompts)
{
    private readonly FeatureWorkflow _features = new(db, clock);

    public async Task<TickReport> TickAsync(bool startup = false, CancellationToken cancellationToken = default)
    {
        var report = new TickReport { At = clock.UtcNow };
        Housekeeping(startup);
        new WorkingCopyAllocator(db, git).Allocate(report);
        await CreatePendingPullRequestsAsync(report, cancellationToken);
        StartEligibleRuns(report);
        return report;
    }

    /// <summary>Starts an import run for a tracker Work Item (WI-7, CL-027). Counts against the agent limit.</summary>
    public WorkflowResult StartImport(Guid workItemId, string reference)
    {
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

        var skill = db.Skills.FirstOrDefault(s => s.Name == skillName);
        if (skill is null)
        {
            return WorkflowResult.Fail($"No skill named '{skillName}' is in the library.");
        }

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
        var prompt = prompts.BuildImport(item, run, skill.Content, reference, workingDirectory);
        return Launch(run, system!, choice!.Model, choice.ThinkingLevel, workingDirectory, prompt, null, null)
            ? WorkflowResult.Success
            : WorkflowResult.Fail(item.LastError ?? "The import agent could not be started.");
    }

    /// <summary>Stops every open run of a Feature or Work Item (CL-032).</summary>
    public void StopRuns(Guid? featureId, Guid? workItemId)
    {
        var featureIds = featureId is null
            ? db.Features.Where(f => f.WorkItemId == workItemId).Select(f => f.Id).ToList()
            : [featureId.Value];
        var runs = db.AgentRuns.Where(r => r.EndedAt == null
                                           && ((r.FeatureId != null && featureIds.Contains(r.FeatureId.Value))
                                               || (workItemId != null && r.WorkItemId == workItemId)))
            .ToList();
        foreach (var run in runs)
        {
            if (run.ProcessId is int pid && launcher.IsAlive(pid))
            {
                launcher.Stop(pid);
            }

            Close(run, AgentRunOutcome.Canceled);
        }

        db.SaveChanges();
    }

    public static string? DossierSkillName(WorkItemSystem system) => system switch
    {
        WorkItemSystem.ADO => "Ado WorkItem Dossier",
        WorkItemSystem.Jira => "Jira WorkItem Dossier",
        WorkItemSystem.Trello => "Trello WorkItem Dossier",
        _ => null,
    };

    private void Housekeeping(bool startup)
    {
        var now = clock.UtcNow;
        foreach (var run in db.AgentRuns.Where(r => r.EndedAt == null).ToList())
        {
            var alive = run.ProcessId is int pid && launcher.IsAlive(pid);
            if (run.Reported)
            {
                if (alive && now - (run.ReportedAt ?? now) > options.ReportedGrace)
                {
                    launcher.Stop(run.ProcessId!.Value);
                    alive = false;
                }

                if (!alive)
                {
                    Close(run, run.Outcome ?? AgentRunOutcome.Completed);
                }

                continue;
            }

            if (!alive)
            {
                if (startup)
                {
                    Close(run, AgentRunOutcome.Released);
                    NoteOnFeature(run, "The run was released after the service restarted: its agent process no longer exists.", block: false);
                }
                else
                {
                    Close(run, AgentRunOutcome.Failed);
                    NoteFailure(run, "The agent exited without completing the step.");
                }

                continue;
            }

            if (now - run.StartedAt > options.AgentTimeout)
            {
                launcher.Stop(run.ProcessId!.Value);
                Close(run, AgentRunOutcome.TimedOut);
                NoteFailure(run, $"The agent was stopped after the {options.AgentTimeout.TotalMinutes:0}-minute timeout.");
            }
        }

        db.SaveChanges();
    }

    private void NoteFailure(AgentRun run, string message)
    {
        if (run.WorkItemId is Guid workItemId)
        {
            var item = db.WorkItems.Single(w => w.Id == workItemId);
            item.LastError = $"{run.Kind} failed: {message}";
            if (run.Kind == AgentRunKind.WorkInit && item.Status == WorkItemStatus.Ready)
            {
                item.Status = WorkItemStatus.Unapproved;
            }

            return;
        }

        NoteOnFeature(run, message, block: run.Kind == AgentRunKind.StepAgent);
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
        if (run.FeatureId is Guid featureId && run.Kind is AgentRunKind.StepAgent or AgentRunKind.Blocked)
        {
            var feature = db.Features.Single(f => f.Id == featureId);
            feature.IsActive = false;
        }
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

            var dossier = PrDossier.Parse(db.FeatureDocs.FirstOrDefault(d => d.FeatureId == feature.Id && d.Type == FileType.PRDossier)?.Contents);
            if (dossier is null)
            {
                _features.Block(feature.Id, LogAuthor.Operator, "The implementation finished without a pull request title and description.");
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
                _features.Block(feature.Id, LogAuthor.Operator, "DevCraft could not create the pull request. " + result.Error);
                continue;
            }

            run.PullRequestDone = true;
            db.SaveChanges();
            _features.MoveToApproval(feature.Id, result.Url!, LogAuthor.Operator);
        }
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
            return;
        }

        foreach (var item in ready)
        {
            if (db.AgentRuns.Any(r => r.WorkItemId == item.Id && r.Kind == AgentRunKind.WorkInit && r.EndedAt == null))
            {
                continue;
            }

            candidates.Add((item.DateCreated, null, () =>
            {
                var run = new AgentRun { Kind = AgentRunKind.WorkInit, WorkItemId = item.Id, StartedAt = clock.UtcNow };
                var workingDirectory = WorkItemFolder(item);
                var prompt = prompts.BuildWorkInit(item, run, db.Projects.OrderBy(p => p.Name).ToList(), workingDirectory);
                return Launch(run, system!, choice!.Model, choice.ThinkingLevel, workingDirectory, prompt, null, null);
            }));
        }
    }

    private void AddFeatureCandidates(List<(DateTime, Guid?, Func<bool>)> candidates, TickReport report)
    {
        var features = db.Features.Include(f => f.WorkItem).Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Where(f => !f.IsActive && f.RepoId != null
                        && f.Status != FeatureStatus.Approval && f.Status != FeatureStatus.Complete && f.Status != FeatureStatus.Canceled)
            .ToList();

        foreach (var feature in features)
        {
            if (feature.Status == FeatureStatus.Implementation && PullRequestPending(feature.Id))
            {
                continue;
            }

            var agent = AgentSelector.Find(db, feature);
            if (agent is null)
            {
                if (feature.Status != FeatureStatus.Blocked)
                {
                    report.NoAgent.Add(feature.Id);
                }

                continue;
            }

            var automation = feature.WorkItem.AutomationLevel;
            var eligible = feature.RunRequested
                           || automation == AutomationLevel.Full
                           || (automation == AutomationLevel.Gated && !agent.Gated);
            if (!eligible)
            {
                continue;
            }

            var kind = AgentRunKind.StepAgent;
            if (feature.Status == FeatureStatus.Blocked)
            {
                kind = AgentRunKind.Blocked;
                var blockedAt = _features.LatestBlock(feature.Id)?.LogDate;
                if (blockedAt is null || db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Blocked && r.StartedAt >= blockedAt))
                {
                    continue;
                }
            }

            var runKind = kind;
            candidates.Add((feature.StatusChangedAt, feature.Id, () => StartFeatureRun(feature, agent, runKind)));
        }
    }

    private bool PullRequestPending(Guid featureId)
    {
        var run = LatestImplementationRun(featureId);
        return run is { Outcome: AgentRunOutcome.Completed, PullRequestDone: false };
    }

    private bool StartFeatureRun(Feature feature, Agent agent, AgentRunKind kind)
    {
        var run = new AgentRun
        {
            Kind = kind,
            FeatureId = feature.Id,
            AgentId = agent.Id,
            Status = feature.Status,
            StartedAt = clock.UtcNow,
        };
        var workingDirectory = WorkingCopyAllocator.PathOf(feature.Repo!);
        string prompt;
        if (kind == AgentRunKind.Blocked)
        {
            prompt = prompts.BuildBlocked(feature, agent, run, workingDirectory);
        }
        else
        {
            var skill = feature.Status == FeatureStatus.Implementation
                ? db.Skills.FirstOrDefault(s => s.Name == AgentPromptBuilder.PrCreationSkillName)?.Content
                : null;
            prompt = prompts.BuildStep(feature, agent, run, workingDirectory, skill);
        }

        feature.RunRequested = false;
        return Launch(run, agent.System, agent.Model.Value, agent.ThinkingLevel?.Value, workingDirectory, prompt, feature, new LogAuthor(agent.Id));
    }

    private void AddReviewCandidates(List<(DateTime, Guid?, Func<bool>)> candidates)
    {
        var features = db.Features.Include(f => f.Repo).ThenInclude(r => r!.RepoGroup)
            .Where(f => f.Status == FeatureStatus.Approval && f.PullRequestUrl != null)
            .ToList();
        foreach (var feature in features)
        {
            if (db.AgentRuns.Any(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review && r.EndedAt == null))
            {
                continue;
            }

            var reviewed = db.AgentRuns
                .Where(r => r.FeatureId == feature.Id && r.Kind == AgentRunKind.Review && r.StartedAt >= feature.StatusChangedAt)
                .Select(r => r.ReviewAgentId)
                .ToHashSet();
            var next = AgentSelector.ReviewAgentsFor(db, feature.ProjectId).FirstOrDefault(a => !reviewed.Contains(a.Id));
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
                };
                var workingDirectory = ReviewDirectory(feature);
                var prompt = prompts.BuildReview(feature, next, run, workingDirectory);
                return Launch(run, next.System, next.Model.Value, next.ThinkingLevel?.Value, workingDirectory, prompt, feature, new LogAuthor(null, next.Id));
            }));
        }
    }

    /// <summary>A free copy in a review group, else the Feature's own copy (RG-8, RG-15).</summary>
    private string ReviewDirectory(Feature feature)
    {
        var busy = db.AgentRuns.Where(r => r.EndedAt == null && r.Kind == AgentRunKind.Review && r.WorkingDirectory != null)
            .Select(r => r.WorkingDirectory!)
            .ToHashSet();
        var reviewCopies = db.Repos.Include(r => r.RepoGroup)
            .Where(r => r.ProjectId == feature.ProjectId && r.RepoGroup != null && r.RepoGroup.ForPrs)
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

    private bool Launch(
        AgentRun run,
        AgentSystem system,
        string model,
        string? thinkingLevel,
        string workingDirectory,
        string prompt,
        Feature? feature,
        LogAuthor? author)
    {
        Directory.CreateDirectory(options.PromptFolder);
        Directory.CreateDirectory(options.RunLogFolder);
        var promptFile = Path.Combine(options.PromptFolder, $"{run.Id:N}.md");
        File.WriteAllText(promptFile, prompt);
        run.WorkingDirectory = workingDirectory;
        db.AgentRuns.Add(run);

        try
        {
            run.ProcessId = launcher.Start(new AgentLaunch(
                run.Id,
                system,
                model,
                thinkingLevel,
                workingDirectory,
                promptFile,
                Path.Combine(options.RunLogFolder, $"{run.Id:N}.log")));
        }
        catch (Exception exception)
        {
            run.EndedAt = clock.UtcNow;
            run.Outcome = AgentRunOutcome.Failed;
            db.SaveChanges();
            NoteFailure(run, $"The agent could not be started: {exception.Message}");
            db.SaveChanges();
            return false;
        }

        if (feature is not null && author is not null)
        {
            if (run.Kind is AgentRunKind.StepAgent or AgentRunKind.Blocked)
            {
                feature.IsActive = true;
            }

            _features.AddLog(feature, LogType.Start, feature.Status, $"{run.Kind} run started.", author with { ProcessId = run.ProcessId.ToString() });
        }

        db.SaveChanges();
        return true;
    }

    private bool TryResolveBuiltIn(out AgentSystem? system, out BuiltInAgentChoice? choice, out string? error)
    {
        choice = options.BuiltInAgents;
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

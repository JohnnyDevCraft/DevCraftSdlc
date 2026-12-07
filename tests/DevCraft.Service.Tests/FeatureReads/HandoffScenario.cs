using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;
using DevCraft.Core.Workflow;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>
/// Drives a Feature through its lifecycle with the production writers (<see cref="FeatureWorkflow"/> and
/// <see cref="AgentRunReporter"/>), so the handoff tests read entries exactly as DevCraft writes them.
/// </summary>
public sealed class HandoffScenario
{
    private readonly ServiceFactory _factory;
    private readonly SteppingClock _clock = new(FeatureSeed.Base);
    private int _nextPid = 4000;

    private HandoffScenario(ServiceFactory factory, Guid featureId, Guid agentId, Guid reviewAgentId, Guid securityAgentId)
    {
        _factory = factory;
        FeatureId = featureId;
        AgentId = agentId;
        ReviewAgentId = reviewAgentId;
        SecurityAgentId = securityAgentId;
    }

    public Guid FeatureId { get; }

    public Guid AgentId { get; }

    public Guid ReviewAgentId { get; }

    public Guid SecurityAgentId { get; }

    public static HandoffScenario Create(ServiceFactory factory, FeatureStatus status = FeatureStatus.Implementation) =>
        factory.WithDb(db =>
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var project = new Project { Name = "Handoff " + suffix, RemoteRepoUrl = "https://example.test/" + suffix };
            var item = new WorkItem { Name = "Handoff item " + suffix, Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
            item.Projects.Add(new WorkItemProject { Project = project, Writes = true });
            var feature = new Feature { Name = "Handoff " + suffix, Status = status, Project = project, WorkItem = item };
            var system = new AgentSystem { Name = "Sys " + suffix, Executable = "claude" };
            var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
            var agent = new Agent { Name = "Implementer " + suffix, System = system, Model = model, Status = FeatureStatus.Implementation, Project = project };
            var review = new ReviewAgent { Name = "Code reviewer " + suffix, System = system, Model = model, Project = project };
            var security = new ReviewAgent { Name = "Security reviewer " + suffix, System = system, Model = model, Project = project };
            db.Features.Add(feature);
            db.Agents.Add(agent);
            db.ReviewAgents.AddRange(review, security);
            db.SaveChanges();
            return new HandoffScenario(factory, feature.Id, agent.Id, review.Id, security.Id);
        });

    public T Db<T>(Func<Core.Data.DevCraftDbContext, T> action) => _factory.WithDb(action);

    private FeatureWorkflow Workflow(Core.Data.DevCraftDbContext db) => new(db, _clock);

    /// <summary>Starts a run as the automation engine does: the run row, then its Start entry with the process ID.</summary>
    public Guid StartRun(AgentRunKind kind = AgentRunKind.StepAgent, Guid? reviewAgentId = null, bool withProcessId = true) =>
        Db(db =>
        {
            var feature = db.Features.Single(f => f.Id == FeatureId);
            var run = new AgentRun
            {
                Kind = kind,
                FeatureId = FeatureId,
                AgentId = reviewAgentId is null ? AgentId : null,
                ReviewAgentId = reviewAgentId,
                Status = feature.Status,
                ProcessId = withProcessId ? _nextPid++ : null,
                StartedAt = _clock.UtcNow,
            };
            db.AgentRuns.Add(run);
            var author = new LogAuthor(run.AgentId, run.ReviewAgentId);
            Workflow(db).AddLog(feature, LogType.Start, feature.Status, FeatureLogMessages.RunStarted(run.Kind), author with { ProcessId = run.ProcessId.ToString() });
            db.SaveChanges();
            return run.Id;
        });

    /// <summary>The run reports completion; then DevCraft opens the pull request and moves the Feature to Approval.</summary>
    public void CompleteImplementation(Guid runId, bool openPullRequest = true)
    {
        Db(db =>
        {
            Assert.True(new AgentRunReporter(db, _clock).CompleteImplementation(runId, "[WI] - Title", "Body", "feature/x").Ok);
            var run = db.AgentRuns.Single(r => r.Id == runId);
            run.EndedAt = _clock.UtcNow;
            db.SaveChanges();
            return 0;
        });
        if (openPullRequest)
        {
            Db(db => Workflow(db).MoveToApproval(FeatureId, "https://github.test/pr/1", LogAuthor.Operator));
        }
    }

    public void EndRun(Guid runId, AgentRunOutcome outcome) => Db(db =>
    {
        var run = db.AgentRuns.Single(r => r.Id == runId);
        run.EndedAt = _clock.UtcNow;
        run.Outcome = outcome;
        db.SaveChanges();
        return 0;
    });

    public Guid Review(Guid reviewAgentId, string text) => Comment(new LogAuthor(ReviewAgentId: reviewAgentId), text);

    public Guid Comment(LogAuthor author, string text)
    {
        Db(db => Workflow(db).Comment(FeatureId, author, text));
        return NewestId();
    }

    public Guid Return(string text, LogAuthor? author = null)
    {
        Assert.True(Db(db => Workflow(db).ReturnToImplementation(FeatureId, text, author)).Ok);
        return NewestId();
    }

    public Guid Block(Guid runId, string text)
    {
        Assert.True(Db(db => new AgentRunReporter(db, _clock).Block(runId, text)).Ok);
        return NewestId();
    }

    public Guid Unblock(string text)
    {
        Assert.True(Db(db => Workflow(db).Unblock(FeatureId, text)).Ok);
        return NewestId();
    }

    public Guid ManualMove(FeatureStatus target)
    {
        Assert.True(Db(db => Workflow(db).ManualMove(FeatureId, target, pullRequestMerged: false, hasActiveRunOrRequest: false, confirmed: true)).Ok);
        return NewestId();
    }

    public Guid Advance(string? content = null)
    {
        Assert.True(Db(db => Workflow(db).Advance(FeatureId, new LogAuthor(AgentId), content ?? "Step done.")).Ok);
        return NewestId();
    }

    /// <summary>A late report from a run whose Feature already moved on: DevCraft logs the ignored-report notice.</summary>
    public Guid LateReport(Guid runId)
    {
        Assert.False(Db(db => new AgentRunReporter(db, _clock).CompleteImplementation(runId, "[WI] - Late", "Body", null)).Ok);
        return NewestId();
    }

    public Guid NewestId() => Db(db => db.FeatureLogs.Where(l => l.FeatureId == FeatureId).OrderByDescending(l => l.LogDate).First().Id);

    public void SetStatus(FeatureStatus status) => Db(db =>
    {
        db.Features.Single(f => f.Id == FeatureId).Status = status;
        db.SaveChanges();
        return 0;
    });

    public void SetRun(Guid runId, Action<AgentRun> change) => Db(db =>
    {
        change(db.AgentRuns.Single(r => r.Id == runId));
        db.SaveChanges();
        return 0;
    });

    /// <summary>One full cycle: an implementation run completes, two reviews and an operator return follow.</summary>
    public (Guid Code, Guid Security, Guid Return) Cycle(string padding = "")
    {
        var run = StartRun();
        CompleteImplementation(run);
        var code = Review(ReviewAgentId, "Code review: fix the cursor." + padding);
        var security = Review(SecurityAgentId, "Security review: redact the token." + padding);
        var back = Return("Please address both reviews." + padding);
        return (code, security, back);
    }
}

using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Service.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// The shared Feature operations give the same results and side effects as the endpoints did, so the API and the
/// directive executor run one path (WI-128 TASK-034, R27, A6).
/// </summary>
[Collection("Service")]
public class FeatureOperationsTests : IClassFixture<ScriptedShellServiceFactory>
{
    private static readonly TimeSpan NoDeadlock = TimeSpan.FromSeconds(5);
    private readonly ScriptedShellServiceFactory _factory;

    public FeatureOperationsTests(ScriptedShellServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    private FeatureOperations Operations => _factory.Services.GetRequiredService<FeatureOperations>();

    private sealed record Seeded(Guid FeatureId, Guid WorkItemId, Guid? RunId, Guid RepoId);

    private Seeded Seed(FeatureStatus status, AgentRunKind? openRun = null, string? pullRequestUrl = null) => _factory.WithDb(db =>
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var project = new Project { Name = "Ops" + suffix, RemoteRepoUrl = "https://example.test/o" };
        var item = new WorkItem { Name = "Ops item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress, AutomationLevel = AutomationLevel.None };
        var repo = new Repo { Project = project, RepoGroup = new RepoGroup { Name = "G" + suffix, Path = "/tmp/devcraft-ops-" + suffix }, FolderName = "o" };
        var feature = new Feature { Name = "Operate me", Status = status, Project = project, WorkItem = item, Repo = repo, PullRequestUrl = pullRequestUrl };
        db.Features.Add(feature);
        AgentRun? run = null;
        if (openRun is AgentRunKind kind)
        {
            run = new AgentRun { Kind = kind, Feature = feature, Status = status };
            feature.IsActive = kind != AgentRunKind.Review;
            db.AgentRuns.Add(run);
        }

        db.SaveChanges();
        return new Seeded(feature.Id, item.Id, run?.Id, repo.Id);
    });

    private T Read<T>(Func<DevCraftDbContext, T> read) => _factory.WithDb(read);

    private Feature FeatureOf(Guid id) => Read(db => db.Features.Single(f => f.Id == id));

    private List<FeatureLog> LogsOf(Guid id) => Read(db => db.FeatureLogs.Where(l => l.FeatureId == id).OrderBy(l => l.LogDate).ToList());

    [Fact]
    public async Task Comment_AddsCommentWithoutStatusChange()
    {
        var seeded = Seed(FeatureStatus.Planning);

        var result = await Operations.CommentAsync(seeded.FeatureId, "a note", OperationContext.Operator);

        Assert.True(result.Result.Ok);
        var log = Assert.Single(LogsOf(seeded.FeatureId));
        Assert.Equal((LogType.Comment, "a note"), (log.Type, log.Content));
        Assert.Equal(FeatureStatus.Planning, FeatureOf(seeded.FeatureId).Status);
    }

    [Fact]
    public async Task Comment_Blank_IsInvalidBeforeLookup()
    {
        var result = await Operations.CommentAsync(Guid.NewGuid(), "  ", OperationContext.Operator);

        Assert.Equal(OperationFailure.Invalid, result.Failure);
        Assert.Equal("Content is required.", result.Result.Error);
    }

    [Fact]
    public async Task Run_IdleFeature_SetsRunRequested()
    {
        var seeded = Seed(FeatureStatus.Planning);

        var result = await Operations.RunAsync(seeded.FeatureId, OperationContext.Operator);

        Assert.True(result.Result.Ok);
        Assert.True(FeatureOf(seeded.FeatureId).RunRequested);
    }

    [Fact]
    public async Task Unblock_BlockedFeature_ReturnsToBlockedFromStatus()
    {
        var seeded = Seed(FeatureStatus.Planning);
        _factory.WithDb(db => new FeatureWorkflow(db, Core.SystemClock.Instance).Block(seeded.FeatureId, LogAuthor.Operator, "need input"));

        var result = await Operations.UnblockAsync(seeded.FeatureId, "here it is", OperationContext.Operator);

        Assert.True(result.Result.Ok);
        Assert.Equal(FeatureStatus.Planning, FeatureOf(seeded.FeatureId).Status);
        Assert.Equal("here it is", LogsOf(seeded.FeatureId).Last().Content);
    }

    /// <summary>A Planning Feature blocked once, with a running resolver for that block.</summary>
    private (Guid FeatureId, Guid ResolverId) BlockedWithResolver() => _factory.WithDb(db =>
    {
        var seeded = Seed(FeatureStatus.Planning);
        new FeatureWorkflow(db, Core.SystemClock.Instance).Block(seeded.FeatureId, LogAuthor.Operator, "need input");
        var feature = db.Features.Single(f => f.Id == seeded.FeatureId);
        var resolver = new AgentRun { Kind = AgentRunKind.Blocked, FeatureId = feature.Id, Status = FeatureStatus.Blocked };
        feature.IsActive = true;
        db.AgentRuns.Add(resolver);
        db.SaveChanges();
        return (feature.Id, resolver.Id);
    });

    /// <summary>WI-133 R3.5, TASK-012: the operator's Unblock stops a running resolver first, then unblocks.</summary>
    [Fact]
    public async Task OperatorUnblock_StopsRunningResolver_BeforeUnblocking()
    {
        var (featureId, resolverId) = BlockedWithResolver();

        var result = await Operations.UnblockAsync(featureId, "the answer is B", OperationContext.Operator);

        Assert.True(result.Result.Ok, result.Result.Error);
        Assert.Equal(AgentRunOutcome.Canceled, Read(db => db.AgentRuns.Single(r => r.Id == resolverId).Outcome));
        var feature = FeatureOf(featureId);
        Assert.Equal((FeatureStatus.Planning, false), (feature.Status, feature.IsActive));
        var logs = LogsOf(featureId);
        var canceled = logs.FindIndex(l => l.Content == Core.Automation.RunMessages.Canceled);
        var answer = logs.FindIndex(l => l.Content == "the answer is B");
        Assert.True(canceled >= 0 && canceled < answer);
    }

    /// <summary>WI-133 A2 (guard): Run while a resolver runs stays refused and never stops or replaces it.</summary>
    [Fact]
    public async Task OperatorRun_WhileResolverActive_Refused_ResolverKeepsRunning()
    {
        var (featureId, resolverId) = BlockedWithResolver();

        var result = await Operations.RunAsync(featureId, OperationContext.Operator);

        Assert.False(result.Result.Ok);
        Assert.Null(Read(db => db.AgentRuns.Single(r => r.Id == resolverId).EndedAt));
        Assert.False(FeatureOf(featureId).RunRequested);
    }

    /// <summary>A blocked Planning Feature whose limit is spent, optionally with a Blocked agent for its Project.</summary>
    private Guid BlockedAtLimit(bool withBlockedAgent) => _factory.WithDb(db =>
    {
        var seeded = Seed(FeatureStatus.Planning);
        new FeatureWorkflow(db, Core.SystemClock.Instance).Block(seeded.FeatureId, LogAuthor.Operator, "need input");
        var feature = db.Features.Single(f => f.Id == seeded.FeatureId);
        feature.ResolutionAttempts = 2;
        feature.ResolutionEscalatedAt = DateTime.UtcNow;
        if (withBlockedAgent)
        {
            var system = new AgentSystem { Name = "Sys" + Guid.NewGuid().ToString("N")[..6], Executable = "claude" };
            var model = new AgentSystemModel { Name = "opus", Value = "opus", AgentSystem = system };
            db.Agents.Add(new Agent { Name = "Blocked " + system.Name, System = system, Model = model, Status = FeatureStatus.Blocked, ProjectId = feature.ProjectId });
        }

        db.SaveChanges();
        return feature.Id;
    });

    /// <summary>WI-133 R5.5: operator Run on a blocked Feature already tried is accepted and resets the count.</summary>
    [Fact]
    public async Task OperatorRun_OnBlockedFeatureAlreadyTried_StartsResolver_AndResetsCount()
    {
        var featureId = BlockedAtLimit(withBlockedAgent: true);

        var result = await Operations.RunAsync(featureId, OperationContext.Operator);

        Assert.True(result.Result.Ok, result.Result.Error);
        var feature = FeatureOf(featureId);
        Assert.True(feature.RunRequested);
        Assert.Null(feature.ResolutionAttempts);
        Assert.Null(feature.ResolutionEscalatedAt);
    }

    /// <summary>WI-133 R5.5: with no Blocked agent the Run would latch, so it is refused with a reason and sets nothing.</summary>
    [Fact]
    public async Task OperatorRun_OnBlockedFeature_NoBlockedAgent_RefusedWithReason_FlagNotSet()
    {
        var featureId = BlockedAtLimit(withBlockedAgent: false);

        var result = await Operations.RunAsync(featureId, OperationContext.Operator);

        Assert.False(result.Result.Ok);
        Assert.Contains("no Blocked agent", result.Result.Error);
        var feature = FeatureOf(featureId);
        Assert.False(feature.RunRequested);
        Assert.Equal(2, feature.ResolutionAttempts);
    }

    [Fact]
    public async Task OperatorUnblock_ResetsCount()
    {
        var featureId = BlockedAtLimit(withBlockedAgent: true);

        var result = await Operations.UnblockAsync(featureId, "the answer is B", OperationContext.Operator);

        Assert.True(result.Result.Ok, result.Result.Error);
        Assert.Null(FeatureOf(featureId).ResolutionAttempts);
        Assert.Null(FeatureOf(featureId).ResolutionEscalatedAt);
    }

    /// <summary>WI-133 R5.5, C6: a comment alone never resets the count and never starts anything.</summary>
    [Fact]
    public async Task Comment_DoesNotResetCount_OrStartAnything()
    {
        var featureId = BlockedAtLimit(withBlockedAgent: true);

        var result = await Operations.CommentAsync(featureId, "the answer is B", OperationContext.Operator);

        Assert.True(result.Result.Ok);
        var feature = FeatureOf(featureId);
        Assert.Equal((2, false, FeatureStatus.Blocked), (feature.ResolutionAttempts, feature.RunRequested, feature.Status));
    }

    [Fact]
    public async Task Return_ApprovalFeature_GoesBackToImplementation()
    {
        var seeded = Seed(FeatureStatus.Approval);

        var result = await Operations.ReturnAsync(seeded.FeatureId, "fix the naming", OperationContext.Operator);

        Assert.True(result.Result.Ok);
        Assert.Equal(FeatureStatus.Implementation, FeatureOf(seeded.FeatureId).Status);
    }

    [Fact]
    public async Task Move_Unconfirmed_WarnsWithReasonsAndChangesNothing()
    {
        var seeded = Seed(FeatureStatus.Implementation, AgentRunKind.StepAgent);

        var result = await Operations.MoveAsync(seeded.FeatureId, FeatureStatus.Approval, confirmed: false, OperationContext.Operator);

        Assert.Contains("agent is running", result.Result.Warning);
        Assert.True(result.Result.ConfirmationReasons.HasFlag(ConfirmationReasons.StopsRun));
        Assert.Null(Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).EndedAt));
    }

    [Fact]
    public async Task Move_Confirmed_StopsRunAndMoves()
    {
        var seeded = Seed(FeatureStatus.Implementation, AgentRunKind.StepAgent);

        var result = await Operations.MoveAsync(seeded.FeatureId, FeatureStatus.Approval, confirmed: true, OperationContext.Operator);

        Assert.True(result.Result.Ok);
        Assert.Equal(AgentRunOutcome.Canceled, Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).Outcome));
        var feature = FeatureOf(seeded.FeatureId);
        Assert.Equal((FeatureStatus.Approval, false), (feature.Status, feature.RunRequested));
        Assert.Equal("Moved from Implementation to Approval by the operator.", LogsOf(seeded.FeatureId).Last().Content);
    }

    [Fact]
    public async Task Complete_Confirmed_StopsReviewAndCompletes()
    {
        var seeded = Seed(FeatureStatus.Approval, AgentRunKind.Review, pullRequestUrl: "https://github.com/o/r/pull/7");

        var result = await Operations.CompleteAsync(seeded.FeatureId, confirmed: true, OperationContext.Operator);

        Assert.True(result.Result.Ok);
        Assert.Equal(AgentRunOutcome.Canceled, Read(db => db.AgentRuns.Single(r => r.Id == seeded.RunId).Outcome));
        Assert.Equal(FeatureStatus.Complete, FeatureOf(seeded.FeatureId).Status);
        Assert.Equal(RepoCleanupStatus.Pending, Read(db => db.Repos.Single(r => r.Id == seeded.RepoId).CleanupStatus));
    }

    [Fact]
    public async Task Complete_Unmerged_WarnsNotMerged()
    {
        var seeded = Seed(FeatureStatus.Approval, pullRequestUrl: "https://github.com/o/r/pull/8");

        var result = await Operations.CompleteAsync(seeded.FeatureId, confirmed: false, OperationContext.Operator);

        Assert.Equal("The pull request is not merged. Complete anyway?", result.Result.Warning);
        Assert.Equal(ConfirmationReasons.PullRequestNotMerged, result.Result.ConfirmationReasons);
        Assert.Equal(FeatureStatus.Approval, FeatureOf(seeded.FeatureId).Status);
    }

    [Fact]
    public async Task UnknownFeature_IsNotFound()
    {
        var result = await Operations.UnblockAsync(Guid.NewGuid(), null, OperationContext.Operator);

        Assert.Equal(OperationFailure.NotFound, result.Failure);
        Assert.Equal("Feature not found.", result.Result.Error);
    }

    [Fact]
    public async Task Run_SerializedWithEngine_TakesTheLockOnceAndFinishes()
    {
        var seeded = Seed(FeatureStatus.Planning);

        var result = await Operations.RunAsync(seeded.FeatureId, OperationContext.Operator with { SerializeWithEngine = true }).WaitAsync(NoDeadlock);

        Assert.True(result.Result.Ok);
        Assert.True(FeatureOf(seeded.FeatureId).RunRequested);
    }

    [Fact]
    public async Task Move_SerializedWithEngine_DoesNotNestTheLock()
    {
        var seeded = Seed(FeatureStatus.Implementation);
        var remote = new OperationContext(LogAuthor.Manager) { SerializeWithEngine = true };

        var result = await Operations.MoveAsync(seeded.FeatureId, FeatureStatus.Approval, confirmed: true, remote).WaitAsync(NoDeadlock);

        Assert.True(result.Result.Ok);
        Assert.Equal("Moved from Implementation to Approval by Manager (remote).", LogsOf(seeded.FeatureId).Last().Content);
    }
}
